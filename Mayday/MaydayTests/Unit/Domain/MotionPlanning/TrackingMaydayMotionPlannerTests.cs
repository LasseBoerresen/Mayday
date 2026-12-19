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
    public async Task GivenGoal_WhenStart_ThenSendsTheStandingTipsToTheStructure()
    {
        // Given
        // A mock structure whose legs were commanded to stand on their footprints records the tips instead of
        // moving joints. The loop runs its first tick at once, on its own thread, so the test waits for the call
        // rather than for a period.
        var standingTips = Stance.GetTipPositionsInThoraxFrameFor(Motion.StandingStill);
        Mock<MaydayStructure> structure = new();
        structure.Setup(s => s.GetCommandedTipPositions())
            .Returns(Timed<MaydayStructureSet<Xyz>>.Passed(standingTips));
        structure.Setup(s => s.GetCommandedPostures())
            .Returns(Timed<MaydayStructureSet<MaydayLegPosture>>.Passed(
                MaydayStructureSet<MaydayLegPosture>.FromSingle(MaydayLegPosture.Standing)));
        TaskCompletionSource<Timed<MaydayStructureSet<Xyz>>> tipsSent =
            new(TaskCreationOptions.RunContinuationsAsynchronously);
        structure
            .Setup(s => s.MoveTipsTo(It.IsAny<Timed<MaydayStructureSet<Xyz>>>()))
            .Callback<Timed<MaydayStructureSet<Xyz>>>(tips => tipsSent.TrySetResult(tips));
        RecordingFatalErrorHandler fatalErrorHandler = new();
        TrackingMaydayMotionPlanner planner = new(
            structure.Object,
            TimeProvider.System,
            fatalErrorHandler,
            Budget,
            WalkingParameters.Default,
            // The planner's regions are built from the map; the neutral one builds fast and covers almost nothing,
            // which does not stop a standing planner from sending its tips.
            LegPostureByPositionMapDictImpl.CreateNeutral(),
            JointLimits.Defaults.SpeedMax,
            TimeSpan.FromSeconds(0.5));
        planner.Goal = Timed<Motion>.Passed(Motion.StandingStill);
        using CancellationTokenSource cts = new();

        // When
        planner.Start(cts.Token);
        var tips = await tipsSent.Task.WaitAsync(TimeSpan.FromSeconds(30));
        await cts.CancelAsync();

        // Then
        // Standing still, the feet stay where their legs were commanded, under the lean fitted to them.
        foreach (var legId in MaydayLegId.AllLegIds)
            TestObjectFactory.AssertXyzEqual(
                legId.ToString(), standingTips[legId], tips.Target[legId], Length.FromMillimeters(0.1));
        Assert.Empty(fatalErrorHandler.Exceptions);
    }
}
