using JetBrains.Annotations;
using Mayday.Domain;
using Mayday.Domain.MotionPlanning;
using Mayday.Domain.MotionPlanning.Internal.Gait;
using MaydayTests.Unit.Base;
using Microsoft.Extensions.Time.Testing;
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
            new InMemoryLegRegionsRepo(),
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

    [Fact]
    public void GivenRegionsSavedForTheCurrentBuild_WhenFirstTickWithAGoal_ThenWalksWithThemWithoutBuilding()
    {
        // Given
        // A build asks the map whether it covers tips; walking only asks it for postures.
        var standingTips = Stance.GetTipPositionsInThoraxFrameFor(Motion.StandingStill);
        Mock<MaydayStructure> structure = new();
        structure.Setup(s => s.GetCommandedTipPositions())
            .Returns(Timed<MaydayStructureSet<Xyz>>.Passed(standingTips));
        structure.Setup(s => s.GetCommandedPostures())
            .Returns(Timed<MaydayStructureSet<MaydayLegPosture>>.Passed(
                MaydayStructureSet<MaydayLegPosture>.FromSingle(MaydayLegPosture.Standing)));
        var map = new CoverageCountingMap();
        var noCells = new LegReachSurvey(
            MaydayLegId.AllLegIds.ToDictionary(l => l, IReadOnlyList<ReachedCell> (_) => []));
        var repo = new InMemoryLegRegionsRepo(LegRegions.BuildKey, noCells);
        FakeTimeProvider clock = new();
        TrackingMaydayMotionPlanner planner = new(
            structure.Object,
            clock,
            new RecordingFatalErrorHandler(),
            Budget,
            WalkingParameters.Default,
            map,
            repo,
            JointLimits.Defaults.SpeedMax,
            TimeSpan.FromSeconds(0.5));
        planner.Goal = Timed<Motion>.Passed(Motion.StandingStill);

        // When
        clock.Advance(TrackingMaydayMotionPlanner.Tick);
        planner.TickOnce();

        // Then
        Assert.True(planner.Status.AppliedLean.IsSome);
        structure.Verify(s => s.MoveTipsTo(It.IsAny<Timed<MaydayStructureSet<Xyz>>>()), Times.Once);
        Assert.Equal(0, map.CoversCalls);
        Assert.Equal(0, repo.Stores);
    }

    // Covers nothing, keeps the current posture, and counts the coverage questions.
    sealed class CoverageCountingMap : LegPostureByPositionMap
    {
        int _coversCalls;

        public int CoversCalls => _coversCalls;

        public MaydayLegPosture GetFor(Xyz tipPosition, MaydayLegPosture currentPosture) => currentPosture;

        public bool Covers(Xyz tipPosition)
        {
            Interlocked.Increment(ref _coversCalls);
            return false;
        }
    }
}
