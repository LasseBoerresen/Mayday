using Generic;
using LanguageExt;
using RobotDomain.Motion;
using RobotDomain.Physics;
using RobotDomain.Structures;
using RobotDomain.Time;
using UnitsNet;

namespace Dynamixel;

/// <summary>
/// General dynamixel initialization and control with regular units   
/// </summary>
/// <remarks>
/// Handles reboot on error at startup
/// </remarks>
/// <param name="_communicationBus"></param>
/// <param name="velocityLimit">
/// The fastest an actuator turns toward its goal: <see cref="Initialize"/> writes it to every actuator as its
/// <c>ProfileVelocity</c>, rounded up to whole velocity steps. The robot owns the value.
/// </param>
/// <exception cref="ArgumentOutOfRangeException">
/// <paramref name="velocityLimit"/> is not positive, which the actuator would read as no limit.
/// </exception>
public class Driver(CommunicationBus _communicationBus, RotationalSpeed velocityLimit) : ActuatorDriver
{
    readonly DynamixelRotationalSpeed _profileVelocity = velocityLimit > RotationalSpeed.Zero
        ? DynamixelRotationalSpeed.FromRotationalSpeed(velocityLimit)
        : throw new ArgumentOutOfRangeException(
            nameof(velocityLimit), velocityLimit, "The actuator reads a velocity limit of 0 as no limit.");
    
    // How many times a single position read is tried before the actuator counts as not answering it.
    const int PositionReadAttempts = 3;

    // TODO use PID values or remove them!
    static uint _POSITION_P_GAIN_SOFT = 500; // 640;  // 200;
    static uint _POSITION_I_GAIN_SOFT = 200;
    static uint _POSITION_D_GAIN_SOFT = 4000;

    /// <summary>
    /// Prepares the actuator for position control: reboots it if it does not answer a ping or reports a hardware error,
    /// sets its velocity limit, rotation direction, PID gains and return delay, and enables torque.
    /// </summary>
    /// <remarks>
    /// The rotation direction is written to the actuator's Drive Mode (EEPROM) with torque disabled. Every other
    /// drive mode is turned off, whatever the actuator had stored, so the velocity limit always applies as a speed.
    /// </remarks>
    public void Initialize(ActuatorId id, RobotDomain.Structures.RotationDirection rotationDirection)
    {
        // A servo in failure mode (overload, overheating, ...) still answers its ping, but stays without torque until
        // rebooted. A silent one is not asked for its status: the read would only time out.
        if (!Ping(id) || HasHardwareError(id))
        {
            Reboot(id);
            HasHardwareError(id); // Logs an error the reboot did not clear.
        }

        TorqueDisable(id);
        SetVelocityLimit(id);
        SetRotationDirection(id, rotationDirection);
        SetPIDGains(id);
        SetReturnDelay(id);
        TorqueEnable(id);
    }

    /// <summary>
    /// Reads the measured angle of every actuator in <paramref name="ids"/> in one transfer.
    /// </summary>
    /// <returns>
    /// The angle of each actuator that answered with a position, by ID. An actuator that did not answer, or whose
    /// answer is not a position (see <see cref="StepAngle.IsStep"/>), is left out and logged.
    /// </returns>
    public IDictionary<ActuatorId, Angle> ReadAngles(IEnumerable<ActuatorId> ids)
    {
        var dynamixelIds = ids.Select(Id.FromBase);
    
        var positionStepsById = _communicationBus.Read(dynamixelIds, ControlRegister.PresentPosition);

        return positionStepsById
            .Where(kvp => IsPosition(kvp.Key, ControlRegister.PresentPosition, kvp.Value))
            .Map(kvp => ((ActuatorId)kvp.Key, StepAngle.ToAngle(kvp.Value)))
            .ToDictionary();
    }

    public void SetGoalAngles(IReadOnlyDictionary<ActuatorId, Angle> goalAnglesByIdMap)
    {
        var goalAngleStepsByIdMap = goalAnglesByIdMap.ToDictionary(
                kvp => Id.FromBase(kvp.Key),
                kvp => StepAngle.ToSteps(kvp.Value));
    
        _communicationBus.Write(goalAngleStepsByIdMap, ControlRegister.GoalPosition);
    }

    public void RotateAt(ActuatorId id, RotationalSpeed speed)
    {
        throw new NotImplementedException();
    }

    /// <summary>Reads the actuator's measured angle, trying up to three times.</summary>
    /// <exception cref="IOException">
    /// No read was answered with a position (see <see cref="StepAngle.IsStep"/>).
    /// </exception>
    public Angle ReadAngle(ActuatorId id) => ReadPosition(id, ControlRegister.PresentPosition);

    public LoadRatio ReadLoadRatio(ActuatorId id)
    {
        var loadSteps = ReadOrZero(id, ControlRegister.PresentLoad);
        
        // TODO Test with real dynamixels, that -1000:1000 range is converted correctly, from uint to int...
        return LoadRatio.FromSteps((int)loadSteps);
    }

    public UnitsNet.Temperature ReadTemperature(ActuatorId id)
    {
        var temperatureSteps = ReadOrZero(id, ControlRegister.PresentTemperature);

        return StepTemperature.ToTemperature(temperatureSteps);
    }

    /// <summary>Reads the angle the actuator is holding as its goal, trying up to three times.</summary>
    /// <exception cref="IOException">
    /// No read was answered with a position (see <see cref="StepAngle.IsStep"/>).
    /// </exception>
    public Angle ReadAngleGoal(ActuatorId id) => ReadPosition(id, ControlRegister.GoalPosition);

    public RotationalSpeed ReadSpeed(ActuatorId id)
    {
        var speedSteps = ReadOrZero(id, ControlRegister.PresentVelocity);
        
        return StepSpeed.ToSpeed(speedSteps);
    }

    Angle ReadPosition(ActuatorId id, ControlRegister cr)
    {
        // A position read here becomes the joint's goal or its measured angle, so a read that was not answered, or was
        // answered with something else than a position, must not pass for one. Try again instead: the bus loses an
        // answer now and then, and the SDK takes any status packet from the actuator for the answer, also a late one
        // to an earlier read.
        for (var attempt = 1; attempt <= PositionReadAttempts; attempt++)
        {
            if (_communicationBus.Read(Id.FromBase(id), cr) is { } steps && IsPosition(id, cr, steps))
                return StepAngle.ToAngle(steps);
        }

        throw new IOException($"{id} did not answer {PositionReadAttempts} reads of {cr.Name} with a position.");
    }

    static bool IsPosition(ActuatorId id, ControlRegister cr, uint steps)
    {
        var isPosition = StepAngle.IsStep(steps);
        if (!isPosition)
            Console.WriteLine($"{DateTime.UtcNow}: {id} answered a read of {cr.Name} with {steps}, which is not a position");

        return isPosition;
    }

    // A read the actuator did not answer counts as 0, which is what the SDK hands back for it. Unlike a position,
    // these values steer nothing: they fill the joint's initial state and decide whether to reboot.
    uint ReadOrZero(ActuatorId id, ControlRegister cr) => _communicationBus.Read(Id.FromBase(id), cr) ?? 0;

    bool HasHardwareError(ActuatorId id)
    {
        var hardwareErrorStatus = ReadOrZero(id, ControlRegister.HardwareErrorStatus);
        if (hardwareErrorStatus != 0)
            Console.WriteLine($"{id} HardwareErrorStatus: {hardwareErrorStatus:b8}");

        return hardwareErrorStatus != 0;
    }

    void Reboot(ActuatorId id)
    {
        Console.WriteLine($"Rebooting {id}");
        _communicationBus.Reboot(Id.FromBase(id));
        Thread.Sleep(300);
        
        var delay = TimeSpan.FromSeconds(0.1);
        var maxDelay = TimeSpan.FromSeconds(5);
        while (Ping(id) != true && delay < maxDelay)
        {   
            Console.WriteLine($"ping failed, ping again in {delay}");
            Thread.Sleep(delay);
            delay *= 2;
        }
    }

    bool Ping(ActuatorId id)
    {
        return _communicationBus.Ping(Id.FromBase(id));
    }

    void SetVelocityLimit(ActuatorId id)
    {
        _communicationBus.Write(Id.FromBase(id), ControlRegister.ProfileVelocity, _profileVelocity.Value);
    }

    void SetPIDGains(ActuatorId id)
    {
        _communicationBus.Write(Id.FromBase(id), ControlRegister.PositionPGain, _POSITION_P_GAIN_SOFT);
        _communicationBus.Write(Id.FromBase(id), ControlRegister.PositionIGain, _POSITION_I_GAIN_SOFT);
        _communicationBus.Write(Id.FromBase(id), ControlRegister.PositionDGain, _POSITION_D_GAIN_SOFT);
    }
    
    void SetReturnDelay(ActuatorId id)
    {
        // must be low, i.e. 0us or 2us for fast robot communicatoin without latency 
        _communicationBus.Write(Id.FromBase(id), ControlRegister.ReturnDelayTime, 0);
    }

    void SetRotationDirection(ActuatorId id, RobotDomain.Structures.RotationDirection rotationDirection)
    {
        // The driver owns the whole Drive Mode register: bit 0 is the direction and every other mode stays off,
        // whatever the servo has stored. SetVelocityLimit relies on the velocity-based profile (bit 2 clear), in
        // which ProfileVelocity is a speed; with bit 2 set the servo would read it as a move duration in ms.
        SetDriveMode(id, RotationDirection.FromDomain(rotationDirection).Value);
    }

    void SetDriveMode(ActuatorId id, uint driveMode)
    {
        _communicationBus.Write(Id.FromBase(id), ControlRegister.DriveMode, driveMode);
    }

    void TorqueEnable(ActuatorId id) => SetTorque(id, true);

    void TorqueDisable(ActuatorId id) => SetTorque(id, false);

    void SetTorque(ActuatorId id, bool value)
    {
        _communicationBus.Write(Id.FromBase(id), ControlRegister.TorqueEnable, Convert.ToUInt32(value));
    }
}
