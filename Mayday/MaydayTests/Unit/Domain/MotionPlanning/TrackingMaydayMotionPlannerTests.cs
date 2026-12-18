using JetBrains.Annotations;
using Mayday.Domain;
using Mayday.Domain.MotionPlanning;
using Moq;
using RobotDomain.Geometry;
using RobotDomain.Time;
using TestSupport;
using UnitsNet;
using Xunit;

namespace MaydayTests.Unit.Domain.MotionPlanning;

[TestSubject(typeof(TrackingMaydayMotionPlanner))]
public class TrackingMaydayMotionPlannerTests
{
    // Test limits, not the measured ones, around the standing-still lean.
    static readonly ReachBudget Budget = new(
        Angle.FromRevolutions(0.05), Length.FromCentimeters(4), Motion.StandingStill.Lean.Xyz);

    [Fact]
    public async Task GivenGoal_WhenStart_ThenSetsTheStructureStanceToTheGoal()
    {
        // Given
        // A mock structure records the stance instead of moving joints. The tracking loop runs its first tick at
        // once, on its own thread, so the test waits for the call rather than for a period.
        Mock<MaydayStructure> structure = new();
        TaskCompletionSource<Timed<Motion>> stanceSet = new(TaskCreationOptions.RunContinuationsAsynchronously);
        structure
            .Setup(s => s.SetStance(It.IsAny<Timed<Motion>>()))
            .Callback<Timed<Motion>>(stance => stanceSet.TrySetResult(stance));
        RecordingFatalErrorHandler fatalErrorHandler = new();
        TrackingMaydayMotionPlanner planner = new(structure.Object, TimeProvider.System, fatalErrorHandler, Budget);
        Timed<Motion> goal = new(
            ArrivalTime: DateTimeOffset.UnixEpoch.AddSeconds(2),
            IssueTime: DateTimeOffset.UnixEpoch,
            Target: Motion.StandingStill with
            {
                Lean = new Transform(Motion.StandingStill.Lean.Xyz + new Xyz(0.01, 0, 0), Q.Unit),
            });
        planner.Goal = goal;
        using CancellationTokenSource cts = new();

        // When
        planner.Start(cts.Token);
        var stance = await stanceSet.Task.WaitAsync(TimeSpan.FromSeconds(5));
        await cts.CancelAsync();

        // Then
        // The goal's arrival time is long past, so the plan samples the goal itself.
        Assert.Equal(goal.Target, stance.Target);
        Assert.Empty(fatalErrorHandler.Exceptions);
    }
}
