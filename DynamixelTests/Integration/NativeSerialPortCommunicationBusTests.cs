using Dynamixel;
using JetBrains.Annotations;
using LanguageExt;
using TestSupport;
using UnitsNet;
using Xunit;
using Xunit.Abstractions;

namespace DynamixelTests.Integration;

[TestSubject(typeof(NativeSerialPortCommunicationBus))]
public class NativeSerialPortCommunicationBusTests(ITestOutputHelper output)
{
    static readonly IReadOnlyList<Id> AllIds = [.. Enumerable.Range(1, 18).Select(i => new Id(i))];

    static readonly Angle FirstGoalOffset = Angle.FromRevolutions(0.025);
    // Well below the offset, so a servo that does not move between the two goals fails.
    static readonly Angle Tolerance = Angle.FromRevolutions(0.0075);
    // Far longer than the way to the first goal takes from any posture.
    static readonly TimeSpan LongestMove = TimeSpan.FromSeconds(5);
    // A servo that lost its power since Mayday's driver last set this has no speed limit, and all 18 starting at full
    // speed together draw the supply down until they reset and stop halfway.
    static readonly DynamixelRotationalSpeed MoveSpeed =
        DynamixelRotationalSpeed.FromRotationalSpeed(RotationalSpeed.FromRevolutionsPerSecond(0.2));

    [PhysicalRobotFact]
    void GivenRobotIsAttached_WhenAllServosAreSentToTwoGoalAngles_ThenEachServosMeasuredAngleReachesBoth()
    {
        // Given
        using var bus = NativeSerialPortCommunicationBus.CreateInitialized().RunUnsafe();
        RebootServosWithAHardwareError(bus);
        bus.Write(AllIds.ToDictionary(id => id, _ => MoveSpeed.Value), ControlRegister.ProfileVelocity);
        bus.Write(AllIds.ToDictionary(id => id, _ => Convert.ToUInt32(true)), ControlRegister.TorqueEnable);

        foreach (var offset in new[] { FirstGoalOffset, Angle.Zero })
        {
            // When
            var goalById = AllIds.ToDictionary(id => id, id => SittingTallAngleOf(id) + offset);
            bus.Write(goalById.ToDictionary(g => g.Key, g => StepAngle.ToSteps(g.Value)), ControlRegister.GoalPosition);

            // Then
            AssertReached(bus, goalById);
        }
    }

    // Mayday's sitting-tall leg posture, so the robot ends the test resting on its body with its legs folded.
    // This project does not reference Mayday, so the posture and the servo numbering are repeated here: each leg
    // has three consecutive ids, coxa, femur, tibia. The femur and tibia angles assume the servos' stored drive
    // mode is forward, as Mayday's driver leaves it.
    static Angle SittingTallAngleOf(Id id) => (id.Value % 3) switch
    {
        1 => Angle.FromRevolutions(0.0),
        2 => Angle.FromRevolutions(-0.25),
        _ => Angle.FromRevolutions(-0.11),
    };

    // A servo that overloaded in an earlier run stays without torque until it is rebooted, and says nothing about this
    // run. Mayday's driver does the same when it starts.
    void RebootServosWithAHardwareError(CommunicationBus bus)
    {
        var failed = bus.Read(AllIds, ControlRegister.HardwareErrorStatus).Where(s => s.Value != 0).ToList();
        foreach (var (id, status) in failed)
        {
            output.WriteLine($"{id} started with hardware error {status:b8}; rebooting it.");
            bus.Reboot(id);
        }

        if (failed.Count > 0)
            Thread.Sleep(TimeSpan.FromSeconds(1));
    }

    void AssertReached(CommunicationBus bus, IReadOnlyDictionary<Id, Angle> goalById)
    {
        var start = TimeProvider.System.GetTimestamp();
        List<string> notReached;
        do
        {
            var stepsById = bus.Read(AllIds, ControlRegister.PresentPosition);
            notReached =
            [
                .. from goal in goalById
                let angle = stepsById.TryGetValue(goal.Key, out var steps) && StepAngle.IsStep(steps)
                    ? StepAngle.ToAngle(steps)
                    : (Angle?)null
                where angle is null || (angle.Value - goal.Value).Abs() > Tolerance
                select $"{goal.Key} at {angle?.Revolutions:F4} rev, goal {goal.Value.Revolutions:F4} rev",
            ];
        }
        while (notReached.Count > 0 && TimeProvider.System.GetElapsedTime(start) < LongestMove);

        output.WriteLine($"Reached after {TimeProvider.System.GetElapsedTime(start).TotalSeconds:F2} s.");
        Assert.True(notReached.Count == 0, $"Servos not at their goal: {string.Join("; ", notReached)}.");
    }
}
