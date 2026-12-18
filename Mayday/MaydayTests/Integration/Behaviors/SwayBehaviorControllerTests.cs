using JetBrains.Annotations;
using Mayday.Behaviors;
using Mayday.Domain;
using Mayday.Domain.MotionPlanning;
using Moq;
using TestSupport;
using Xunit;
using MaydayTestObjectMother = MaydayTests.Integration.Domain.Base.TestObjectMother;

namespace MaydayTests.Integration.Behaviors;

[TestSubject(typeof(SwayBehaviorController))]
public class SwayBehaviorControllerTests
{
    [Fact]
    public void GivenCancelledToken_WhenStart_ThenWakesUpIntoStandingWideAndSetsNoGoal()
    {
        // Given
        using CancellationTokenSource cts = new();
        cts.Cancel();
        var structure = MaydayTestObjectMother.CreateEchoStructureWithDefaultMap();
        var planner = new TrackingMaydayMotionPlanner(
            structure, TimeProvider.System, new RecordingFatalErrorHandler(), ReachBudget.Measured);
        var controller = new SwayBehaviorController(
            planner,
            new DefaultMaydayDirectMotionCommander(structure),
            cts.Token,
            TimeProvider.System,
            new RecordingFatalErrorHandler());

        // When
        controller.Start();

        // Then
        Assert.All(structure.GetPostures(), posture => Assert.Equal(MaydayLegPosture.StandingWide, posture));
        Assert.True(planner.Goal.IsNone);
    }

    [Fact]
    public async Task GivenStopBeforeStart_WhenStart_ThenWakesUpAndReturnsWithoutStartingThePlanner()
    {
        // Given
        var structure = MaydayTestObjectMother.CreateEchoStructureWithDefaultMap();
        var planner = new Mock<MaydayMotionPlanner>();
        var controller = new SwayBehaviorController(
            planner.Object,
            new DefaultMaydayDirectMotionCommander(structure),
            CancellationToken.None,
            TimeProvider.System,
            new RecordingFatalErrorHandler());
        await controller.StopAsync(CancellationToken.None);

        // When
        controller.Start();

        // Then
        Assert.All(structure.GetPostures(), posture => Assert.Equal(MaydayLegPosture.StandingWide, posture));
        planner.Verify(p => p.Start(It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task GivenSwaySettingGoals_WhenStopAsync_ThenCompletesAtOnceClearsTheGoalAndStartReturns()
    {
        // Given
        using CancellationTokenSource cts = new();
        var structure = MaydayTestObjectMother.CreateEchoStructureWithDefaultMap();
        var planner = new TrackingMaydayMotionPlanner(
            structure, TimeProvider.System, new RecordingFatalErrorHandler(), ReachBudget.Measured);
        var controller = new SwayBehaviorController(
            planner,
            new DefaultMaydayDirectMotionCommander(structure),
            cts.Token,
            TimeProvider.System,
            new RecordingFatalErrorHandler());
        var startTask = Task.Run(controller.Start);
        await WaitUntil(() => planner.Goal.IsSome);

        // When
        var stopTask = controller.StopAsync(CancellationToken.None);

        // Then
        Assert.True(stopTask.IsCompletedSuccessfully);
        Assert.True(planner.Goal.IsNone);
        // The sway loop sees its cancelled token at the end of its 2 s period.
        await startTask.WaitAsync(MaxWait);
        Assert.True(planner.Goal.IsNone);
        Assert.False(cts.IsCancellationRequested);

        // Ends the planner's loop.
        await cts.CancelAsync();
    }

    // Only guards against a hung test; wake-up takes 2 s and a sway period 2 s.
    static readonly TimeSpan MaxWait = TimeSpan.FromSeconds(10);

    static async Task WaitUntil(Func<bool> condition)
    {
        var deadline = DateTime.UtcNow + MaxWait;
        while (!condition())
        {
            Assert.True(DateTime.UtcNow < deadline, "The condition did not become true in time.");
            await Task.Delay(TimeSpan.FromMilliseconds(10));
        }
    }
}
