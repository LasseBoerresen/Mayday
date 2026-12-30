using Dynamixel;
using LanguageExt;
using Mayday.Domain;
using RobotDomain.Motion;
using RobotDomain.Time;
using UnitsNet;
using Xunit;

namespace MaydayTests.Integration.Base;

/// <summary>
/// The real Mayday for a physical test: its structure on the robot's joints, and what its servos report. Assembled as
/// <see cref="DynamixelJointFactory.Create(RotationalSpeed, CancellationTokenSource, TimeProvider, FatalErrorHandler)"/>
/// does, but keeping the bus, so a test can read the servos' registers beside the joint loop and release the port.
/// </summary>
internal sealed class ConnectedMayday : IDisposable
{
    static readonly TimeSpan SitDuration = TimeSpan.FromSeconds(2);
    const int ReadAttempts = 5;

    readonly CommunicationBus _bus;
    readonly DynamixelJointFactory _jointFactory;

    ConnectedMayday(CommunicationBus bus, LegPostureByPositionMap legPostureByPositionMap)
    {
        _bus = bus;
        _jointFactory = new DynamixelJointFactory(new PeriodicallyBatchedJointDriver(
            new Driver(bus, JointLimits.Defaults.SpeedMax),
            new JointStateCacheDictImpl(),
            new CancellationTokenSource(),
            TimeProvider.System,
            new FailFastFatalErrorHandler()));
        Structure = new MaydayStructureFactory(new MaydayLegFactory(_jointFactory, legPostureByPositionMap))
            .CreateDefault();
    }

    /// <summary>
    /// Opens the robot's port, initializes every servo, which enables its torque and clears an earlier hardware error,
    /// and starts the joint loop.
    /// </summary>
    internal static ConnectedMayday Connect(LegPostureByPositionMap legPostureByPositionMap) =>
        new(NativeSerialPortCommunicationBus.CreateInitialized().RunUnsafe(), legPostureByPositionMap);

    internal DefaultMaydayStructure Structure { get; }

    /// <summary>
    /// Moves every leg to <paramref name="posture"/> over <paramref name="duration"/> and blocks until then. For use
    /// while no planner moves the robot.
    /// </summary>
    internal void MoveTo(MaydayLegPosture posture, TimeSpan duration)
    {
        Structure.SetPostureForAllLegs(TimeProvider.System.ScheduleIn(posture, duration));
        Thread.Sleep(duration);
    }

    /// <summary>
    /// Lowers the robot onto its belly with its legs folded, so no servo is left carrying it when the test ends.
    /// </summary>
    internal void Sit() => MoveTo(MaydayLegPosture.Sitting, SitDuration);

    /// <summary>
    /// Asserts that every servo answers and none reports a hardware error, such as an overload, which turns its torque
    /// off until it is rebooted.
    /// </summary>
    internal void AssertNoHardwareErrors()
    {
        var ids = MaydayLegId.AllLegIds
            .SelectMany(legId => Enumerable.Range(1, MaydayLeg.JointCount).Select(legId.JointId))
            .Select(jointId => Id.FromBase(jointId))
            .ToList();
        // An answer also gets lost when the computer is busy, so only a servo that stays silent counts as a problem.
        Dictionary<Id, uint> statusById = [];
        for (var attempt = 0; attempt < ReadAttempts && statusById.Count < ids.Count; attempt++)
            foreach (var (id, status) in _bus.Read(
                ids.Where(id => !statusById.ContainsKey(id)).ToList(), ControlRegister.HardwareErrorStatus))
                statusById[id] = status;

        var problems = ids
            .Where(id => !statusById.TryGetValue(id, out var status) || status != 0)
            .Select(id => statusById.TryGetValue(id, out var status) ? $"{id}: {status:b8}" : $"{id}: no answer")
            .ToList();
        Assert.True(problems.Count == 0, $"Servos with a hardware error: {string.Join(", ", problems)}.");
    }

    /// <summary>Stops the joint loop and releases the robot's port. The servos keep holding their last goal.</summary>
    public void Dispose()
    {
        _jointFactory.Dispose();
        _bus.Dispose();
    }
}
