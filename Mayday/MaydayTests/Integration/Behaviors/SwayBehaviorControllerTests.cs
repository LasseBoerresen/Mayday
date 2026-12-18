using JetBrains.Annotations;
using Mayday.Behaviors;
using Mayday.Domain;
using Mayday.Domain.MotionPlanning;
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
}
