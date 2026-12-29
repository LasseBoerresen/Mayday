using JetBrains.Annotations;
using LanguageExt;
using Mayday.Domain;
using Mayday.Domain.Components;
using Mayday.Domain.MotionPlanning;
using Mayday.Domain.MotionPlanning.Internal.Gait;
using MaydayTests.Integration.Domain.MotionPlanning.Base;
using Microsoft.Extensions.Time.Testing;
using RobotDomain.Geometry;
using RobotDomain.Structures;
using RobotDomain.Time;
using TestSupport;
using UnitsNet;
using Xunit;
using Xunit.Abstractions;
using Length = UnitsNet.Length;
using MaydayTestObjectMother = MaydayTests.Integration.Domain.Base.TestObjectMother;

namespace MaydayTests.Integration.Domain.MotionPlanning;

/// <summary>
/// Stands an echo Mayday up and sits it down, and checks from the tips the looked-up postures reach that no foot moves
/// sideways while it may carry weight: the feet move only straight up and down over their footprints, apart from the
/// move through the air from sitting. One stand-up runs through a started planner on the real clock; the others run on
/// a <see cref="SimulatedClock"/> that ticks the planner.
/// </summary>
// One planner ticks on the real clock, so these run without parallel tests (WallClockCollection).
[Collection(nameof(WallClockCollection))]
[TestSubject(typeof(StandUpSitDown))]
public class StandUpSitDownTests(ITestOutputHelper output)
{
    static readonly TimeProvider TimeProvider = TimeProvider.System;

    // The posture map's lookup error at the footprints, about 0.002 m on echo, with margin.
    static readonly Length LargestSideways = Length.FromMeters(0.003);

    // The FK of the looked-up postures misses a target by the map's error.
    static readonly Length TipTolerance = Length.FromMeters(0.003);

    // Only guards against a hung test: standing up takes about 8 s once the planner's regions are built, about 12 s.
    static readonly TimeSpan MaxWait = TimeSpan.FromMinutes(1);

    static readonly TimeSpan Tick = TrackingMaydayMotionPlanner.Tick;

    // How long StandUpSitDown gives the planner to land its feet and turn idle once its goal is cleared.
    static readonly TimeSpan TurnIdleTime = TimeSpan.FromSeconds(5);

    // How long the legs' regions take to build on the robot, during which the planner's first tick waits.
    static readonly TimeSpan RegionsBuildTime = TimeSpan.FromSeconds(12);

    // A rise over RiseDuration takes one tick per Tick; a tenth fewer allows for rounding and for the stand-up renewing
    // the goal a tick before the planner takes over. The lean shift rate stretches it to about 90.
    static readonly int LeastRiseTicks = (int)(StandUpSitDown.RiseDuration / Tick * 0.9);

    // Within this of the standing height, the body has risen.
    static readonly Length LeanReached = Length.FromMeters(0.001);

    [Fact]
    public void GivenSittingEchoRobot_WhenStandUp_ThenTheFeetHoverOverTheirRiseFootprintsStayThereWhileTheBodyRisesAndStepHome()
    {
        // Given
        // The one stand-up here whose planner runs its own loop, beside the thread that stands up, as on the robot.
        using var robot = new EchoRobot(TimeProvider);

        // When
        robot.StandUpSitDown.StandUp(robot.Cancellation.Token);

        // Then
        Assert.True(robot.Planner.Goal.Exists(g => g.Target == Motion.StandingStill), "The standing goal is not set.");
        AssertAtLean(robot.Planner.Status, Motion.StandingStill.Lean);
        var reached = robot.Structure.ReachedTips;
        var risen = LastRisen(reached);
        output.WriteLine($"{reached.Count} tip sets reached; the body stood at the rise width until set {risen}.");
        Assert.True(risen > 0, "The body never stood at the rise width.");
        AssertTipsNear("hovering", HoverTips(), reached[0]);
        AssertNoFootMovesSideways("rising", reached.Take(risen + 1).ToList());
        AssertTipsNear("standing", Stance.GetTipPositionsInThoraxFrameFor(Motion.StandingStill), reached[^1]);
    }

    [Fact]
    public void GivenDefaultMap_WhenStandingAtTheRiseWidthAtEveryHeightFromHoverToStanding_ThenEveryFootIsInItsHardRegion()
    {
        // Given
        var regions = LegRegions.For(new PostureMapLegReach(MaydayTestObjectMother.DefaultLegPostureByPositionMap));
        var heights = Enumerable.Range(0, HeightSamples + 1)
            .Select(k => StandUpSitDown.HoverDepth
                + (Motion.StandingStill.Lean.Xyz.Z - StandUpSitDown.HoverDepth) * k / HeightSamples)
            .ToList();

        // When
        var outside = (
            from height in heights
            from legId in MaydayLegId.AllLegIds
            let footprint = Stance.GetFootprintInGroundFrameFor(legId, StandUpSitDown.RiseStanceRadius)
            from offset in SeedOffsets
            let point = new Xyz(footprint.X, footprint.Y, -height) + offset
            where !regions.InHard(legId, point.ViewedFrom(legId))
            select $"{legId} at {height.Meters:F4} m, {offset} m off").ToList();

        // Then
        Assert.True(outside.Count == 0, "Outside the hard region: " + string.Join("; ", outside));
    }

    [Fact]
    public void GivenDefaultWalkingParameters_WhenReadingTheRiseWidth_ThenItLiesInsideTheStanceWidthRange()
    {
        // Given
        var range = WalkingParameters.Default.StanceWidthRange;

        // When
        var riseWidth = StandUpSitDown.RiseStanceRadius;

        // Then: the planner walks it unclamped, so no foot steps while the body is low.
        Assert.InRange(riseWidth, range.Min, range.Max);
    }

    [Fact]
    public void GivenTheStandingHeightAndReachBudget_WhenTheCommanderLandsTheBody_ThenItLowersNoFasterThan0_01MetersPerSecond()
    {
        // Given: the planner lowers the body as far as the reach budget lets it below the standing lean, less the
        // 0.001 m StandUpSitDown keeps so rounding never clamps its goal.
        var lowestPlanned =
            Motion.StandingStill.Lean.Xyz.Z - ReachBudget.Measured.MaxShift + Length.FromMeters(0.001);

        // When
        var speed = (lowestPlanned - StandUpSitDown.HoverDepth) / StandUpSitDown.LandDuration;

        // Then: the loaded body comes down as slowly as it did from the old 0.08 m standing height.
        // A nanometre per second absorbs the floating-point rounding of exactly 0.01 m/s.
        Assert.True(
            speed <= Speed.FromMetersPerSecond(0.01 + 1e-9),
            $"The commander lowers the body at {speed.MetersPerSecond:F5} m/s.");
    }

    [Fact]
    public void GivenAPlannerThatTakesOverLongAfterTheStandingGoalIsSet_WhenStandUp_ThenTheBodyRisesOverRiseDuration()
    {
        // Given
        // The first tick is held back for as long as the legs' regions take to build on the robot, which a planner
        // whose regions are cached never waits.
        SimulatedClock clock = new();
        var structure = MaydayTestObjectMother.CreateEchoStructureWithDefaultMap();
        structure.SetPostureForAllLegs(Timed<MaydayLegPosture>.Passed(MaydayLegPosture.Sitting));
        var planner = MaydayTestObjectMother.CreatePlannerWithDefaultMap(structure, clock);
        var standUpSitDown = new StandUpSitDown(
            new DefaultMaydayDirectMotionCommander(structure, planner), planner, clock);
        DateTimeOffset? goalSetAt = null;
        TimeSpan? riseLeftAtTakeOver = null;
        var ticks = 0;
        var hasRisen = false;
        clock.Ticked += () =>
        {
            if (planner.Goal.IsNone)
                return;
            goalSetAt ??= clock.GetUtcNow();
            if (clock.GetUtcNow() - goalSetAt < RegionsBuildTime)
                return;

            riseLeftAtTakeOver ??= planner.Goal.Map(g => g.ArrivalTime - clock.GetUtcNow()).IfNone(TimeSpan.Zero);
            planner.TickOnce();
            if (hasRisen)
                return;
            ticks++;
            hasRisen = planner.Status.AppliedLean.Exists(
                lean => lean.Xyz.Z >= Motion.StandingStill.Lean.Xyz.Z - LeanReached);
        };

        // When
        standUpSitDown.StandUp(CancellationToken.None);

        // Then
        output.WriteLine($"The body rose over {ticks} ticks.");
        // The lean shift rate alone makes the rise last longer than RiseDuration, so its ticks do not show whether the
        // goal was still ahead when the planner took over.
        Assert.True(
            riseLeftAtTakeOver >= StandUpSitDown.RiseDuration - Tick,
            $"The goal was due {riseLeftAtTakeOver} after the planner took over, not {StandUpSitDown.RiseDuration}.");
        Assert.True(hasRisen, "The body never rose.");
        AssertAtLean(planner.Status, Motion.StandingStill.Lean);
        Assert.True(
            ticks >= LeastRiseTicks,
            $"The body rose over {ticks} ticks, not over {StandUpSitDown.RiseDuration} ({LeastRiseTicks} at least).");
    }

    [Fact]
    public void GivenSittingEchoRobot_WhenTheFeetMoveToTheirHoverPointsInJointSpace_ThenNoTipDipsBelowItsSittingHeight()
    {
        // Given
        // The joint driver turns each joint at a steady rate from one target to the next, so a commander move from
        // Sitting to the hover points passes through the postures in between; the belly carries the body only while
        // every tip stays above where Sitting holds it.
        var echo = MaydayTestObjectMother.CreateEchoStructureWithDefaultMap();
        echo.SetPostureForAllLegs(Timed<MaydayLegPosture>.Passed(MaydayLegPosture.Sitting));
        var sittingPostures = echo.GetPostures();
        var sittingTips = echo.GetPositionsOf(LinkName.Tip);
        echo.MoveTipsTo(Timed<MaydayStructureSet<Xyz>>.Passed(HoverTips()));
        var hoverPostures = echo.GetPostures();

        // When
        List<MaydayStructureSet<Xyz>> path = [];
        for (var step = 0; step <= JointPathSamples; step++)
        {
            var fraction = (double)step / JointPathSamples;
            echo.SetPosture(Timed<MaydayStructurePosture>.Passed(MaydayStructurePosture.FromSet(
                sittingPostures.CombineWith(hoverPostures, (a, b) => Between(a, b, fraction)))));
            path.Add(echo.GetPositionsOf(LinkName.Tip));
        }

        // Then
        foreach (var legId in MaydayLegId.AllLegIds)
        {
            var lowest = path.Min(tips => tips[legId].Z);
            output.WriteLine($"{legId}: lowest {lowest.Meters:F4} m, sitting {sittingTips[legId].Z.Meters:F4} m.");
            Assert.True(
                lowest >= sittingTips[legId].Z - RoundingTolerance,
                $"{legId} dips to {lowest.Meters:F4} m, below its sitting height {sittingTips[legId].Z.Meters:F4} m.");
        }
    }

    [Fact]
    public void GivenEchoRobotStandingWiderThanTheRiseWidth_WhenSitDown_ThenTheFeetStepToTheRiseWidthAndTheBodyLowersOverThemAndTheLegsSit()
    {
        // Given
        // The feet start off both their default and their rise footprints, as after walking wide; no width in the
        // range is narrower than the default by more than the settle tolerance, so the feet stand wider than the rise
        // width and first step in to it.
        SimulatedClock clock = new();
        using var robot = new EchoRobot(clock);
        robot.StandUpSitDown.StandUp(robot.Cancellation.Token);
        var wide = Motion.StandingStill with { StanceRadius = WideStanceRadius };
        robot.Planner.Goal = clock.ScheduleIn(wide, TimeSpan.FromSeconds(1));
        clock.RunFor(TimeSpan.FromSeconds(6));
        AssertTipsNear("standing wide", Stance.GetTipPositionsInThoraxFrameFor(wide), robot.Structure.ReachedTips[^1]);
        var sentBefore = robot.Structure.ReachedTips.Count;

        // When
        robot.StandUpSitDown.SitDown(robot.Cancellation.Token);

        // Then
        var reached = robot.Structure.ReachedTips.Skip(sentBefore).ToList();
        var firstDownAtRiseWidth = reached.FindIndex(tips => TipsAreNear(
            Stance.GetTipPositionsInThoraxFrameFor(AtRiseWidth), tips));
        output.WriteLine(
            $"{reached.Count} tip sets sent; the feet were at the rise width from set {firstDownAtRiseWidth}.");
        Assert.True(
            firstDownAtRiseWidth > 0, "The feet did not start off their rise footprints, or never got there.");
        AssertNoFootMovesSideways("lowering", reached.Skip(firstDownAtRiseWidth).ToList());
        AssertTipsNear("landed", HoverTips(), reached[^1]);
        Assert.All(robot.Structure.GetPostures(), posture => Assert.Equal(MaydayLegPosture.Sitting, posture));
        Assert.True(robot.Planner.Status.IsIdle, "The planner is not idle after sitting down.");
        Assert.True(robot.Planner.Goal.IsNone, "A goal is left on the planner.");
    }

    [Fact]
    public void GivenEchoRobotThatStoodUpAndSatDown_WhenStandUp_ThenItStandsAgain()
    {
        // Given
        using var robot = new EchoRobot(new SimulatedClock());
        robot.StandUpSitDown.StandUp(robot.Cancellation.Token);
        robot.StandUpSitDown.SitDown(robot.Cancellation.Token);
        var sentBefore = robot.Structure.ReachedTips.Count;

        // When
        robot.StandUpSitDown.StandUp(robot.Cancellation.Token);

        // Then
        AssertAtLean(robot.Planner.Status, Motion.StandingStill.Lean);
        var reached = robot.Structure.ReachedTips.Skip(sentBefore).ToList();
        AssertTipsNear("standing again", Stance.GetTipPositionsInThoraxFrameFor(Motion.StandingStill), reached[^1]);
        var risen = LastRisen(reached);
        Assert.True(risen > 0, "The body never stood at the rise width again.");
        AssertNoFootMovesSideways("rising again", reached.Take(risen + 1).ToList());
    }

    [Fact]
    public void GivenAStandUpStoppedBeforeThePlannerTookOver_WhenSitDown_ThenTheLegsSitAndNoGoalIsLeft()
    {
        // Given
        // The feet are on their way over their footprints, the belly carries the body, and the planner has the
        // standing goal but waits for the feet to arrive before it takes over.
        SimulatedClock clock = new();
        using var robot = new EchoRobot(clock);
        robot.Structure.MoveTipsTo(clock.ScheduleIn(HoverTips(), TimeSpan.FromMinutes(10)));
        robot.Planner.Goal = clock.ScheduleIn(Motion.StandingStill, StandUpSitDown.RiseDuration);
        clock.RunFor(Tick);
        Assert.True(robot.Planner.Status.IsSeeding, "The planner does not wait for the feet.");

        // When
        robot.StandUpSitDown.SitDown(robot.Cancellation.Token);

        // Then
        Assert.All(robot.Structure.GetPostures(), posture => Assert.Equal(MaydayLegPosture.Sitting, posture));
        Assert.True(robot.Planner.Goal.IsNone, "A goal is left on the planner.");
        Assert.True(robot.Planner.Status.IsIdle, "The planner is not idle after sitting down.");
    }

    [Fact]
    public void GivenStandingUp_WhenCancelledWhileTheBodyRises_ThenStopsClearsTheGoalAndCanSitDown()
    {
        // Given
        SimulatedClock clock = new();
        using var robot = new EchoRobot(clock);
        var partWayUp = Motion.StandingStill.Lean.Xyz.Z - Length.FromMeters(0.01);
        var cancelledPartWayUp = false;
        clock.Ticked += () =>
        {
            if (cancelledPartWayUp
                || robot.Planner.Status.IsSeeding
                || !robot.Planner.Status.AppliedLean.Exists(lean => lean.Xyz.Z < partWayUp))
                return;
            cancelledPartWayUp = true;
            robot.Cancellation.Cancel();
        };

        // When
        var exception = Record.Exception(() => robot.StandUpSitDown.StandUp(robot.Cancellation.Token));

        // Then
        Assert.True(cancelledPartWayUp, "The body never started rising.");
        Assert.IsAssignableFrom<OperationCanceledException>(exception);
        Assert.True(robot.Planner.Goal.IsNone, "The standing goal was left on the planner.");
        clock.RunFor(TurnIdleTime);
        Assert.True(robot.Planner.Status.IsIdle, "The planner did not turn idle.");
        using CancellationTokenSource sitDownCancellation = new(MaxWait);
        robot.StandUpSitDown.SitDown(sitDownCancellation.Token);
        Assert.All(robot.Structure.GetPostures(), posture => Assert.Equal(MaydayLegPosture.Sitting, posture));
    }

    [Fact]
    public void GivenStandingUp_WhenCancelledWhileTheFeetStepIn_ThenStopsAndClearsTheGoal()
    {
        // Given
        SimulatedClock clock = new();
        using var robot = new EchoRobot(clock);
        var cancelledSteppingIn = false;
        clock.Ticked += () =>
        {
            if (cancelledSteppingIn || !robot.Planner.Goal.Exists(goal => goal.Target == Motion.StandingStill))
                return;
            cancelledSteppingIn = true;
            robot.Cancellation.Cancel();
        };

        // When
        var exception = Record.Exception(() => robot.StandUpSitDown.StandUp(robot.Cancellation.Token));

        // Then
        Assert.True(cancelledSteppingIn, "The feet never started stepping in.");
        Assert.IsAssignableFrom<OperationCanceledException>(exception);
        Assert.True(robot.Planner.Goal.IsNone, "The standing goal was left on the planner.");
    }

    [Fact]
    public void GivenAPlannerThatNeverTicks_WhenStandUp_ThenTimesOutWithTheStatus()
    {
        // Given
        // The planner is not started, so the body never rises; the fake clock runs the waits out at once.
        FakeTimeProvider clock = new();
        var structure = MaydayTestObjectMother.CreateEchoStructureWithDefaultMap();
        structure.SetPostureForAllLegs(Timed<MaydayLegPosture>.Passed(MaydayLegPosture.Sitting));
        var planner = MaydayTestObjectMother.CreatePlannerWithDefaultMap(structure, clock);
        var standUpSitDown = new StandUpSitDown(
            new DefaultMaydayDirectMotionCommander(structure, planner), planner, clock);

        // When
        var standing = Task.Run(() => standUpSitDown.StandUp(CancellationToken.None));
        // Ten minutes of fake time at most, so a broken timeout fails instead of hanging.
        for (var second = 0; second < 600 && !standing.IsCompleted; second++)
        {
            clock.Advance(TimeSpan.FromSeconds(1));
            Thread.Sleep(TimeSpan.FromMilliseconds(1));
        }

        // Then
        Assert.True(standing.IsCompleted, "The stand-up never timed out.");
        var exception = Assert.Throws<TimeoutException>(() => standing.GetAwaiter().GetResult());
        Assert.Contains("take over", exception.Message);
        Assert.Contains("applied lean", exception.Message);
    }

    // Body heights sampled from the hover height to standing: 0.0045 m apart, well within a region cell of 1/64 m.
    const int HeightSamples = 20;

    // Where the planner may seed a foot around its footprint: the posture map's lookup error in any direction.
    static readonly Xyz[] SeedOffsets =
    [
        Xyz.Zero,
        new(TipTolerance, Length.Zero, Length.Zero), new(-TipTolerance, Length.Zero, Length.Zero),
        new(Length.Zero, TipTolerance, Length.Zero), new(Length.Zero, -TipTolerance, Length.Zero),
        new(Length.Zero, Length.Zero, TipTolerance), new(Length.Zero, Length.Zero, -TipTolerance),
    ];

    // Fine enough that the lowest tip between two samples is within a fraction of a millimetre of the sampled one.
    const int JointPathSamples = 100;

    // The first sample is Sitting itself; forward kinematics rounds it to well within this.
    static readonly Length RoundingTolerance = Length.FromMeters(0.0001);

    static MaydayLegPosture Between(MaydayLegPosture from, MaydayLegPosture to, double fraction) =>
        new(
            from.CoxaAngle + (to.CoxaAngle - from.CoxaAngle) * fraction,
            from.FemurAngle + (to.FemurAngle - from.FemurAngle) * fraction,
            from.TibiaAngle + (to.TibiaAngle - from.TibiaAngle) * fraction);

    // Standing at the width the body rises and lowers at.
    static readonly Motion AtRiseWidth = Motion.StandingStill with { StanceRadius = StandUpSitDown.RiseStanceRadius };

    // Inside the stance width range, 0.03 m wider than the rise width: farther than the settle tolerance, so the feet
    // step, and within one step.
    static readonly Length WideStanceRadius = Length.FromMeters(0.28);

    // Where the tips hover before the body rises and after it has sat down: over the footprints at the rise width.
    static MaydayStructureSet<Xyz> HoverTips() =>
        Stance.GetTipPositionsInThoraxFrameFor(AtRiseWidth with
        {
            Lean = Transform.FromXyz(new Xyz(Length.Zero, Length.Zero, StandUpSitDown.HoverDepth)),
        });

    // The last tip set before the feet step in from the rise width: the body has risen, and no foot has lifted yet.
    static int LastRisen(IReadOnlyList<MaydayStructureSet<Xyz>> reached) =>
        reached.ToList().FindLastIndex(tips => TipsAreNear(Stance.GetTipPositionsInThoraxFrameFor(AtRiseWidth), tips));

    static void AssertAtLean(MaydayPlannerStatus status, Transform lean)
    {
        var applied = status.AppliedLean.IfNone(() => throw new InvalidOperationException("No applied lean."));
        Assert.True(
            (applied.Xyz - lean.Xyz).Length <= Length.FromMeters(0.001),
            $"The body is at {applied.Xyz} m, not {lean.Xyz} m.");
    }

    static bool TipsAreNear(MaydayStructureSet<Xyz> expected, MaydayStructureSet<Xyz> actual) =>
        expected.CombineWith(actual, (e, a) => (e - a).Length <= TipTolerance).All(near => near);

    static void AssertTipsNear(string id, MaydayStructureSet<Xyz> expected, MaydayStructureSet<Xyz> actual)
    {
        foreach (var legId in MaydayLegId.AllLegIds)
            TestObjectFactory.AssertXyzEqual($"{id}, {legId}", expected[legId], actual[legId], TipTolerance);
    }

    // The body moves only up and down, so a foot that stays put on the ground keeps its thorax-frame x and y.
    void AssertNoFootMovesSideways(string id, IReadOnlyList<MaydayStructureSet<Xyz>> reached)
    {
        foreach (var legId in MaydayLegId.AllLegIds)
        {
            var first = reached[0][legId];
            var farthest = reached.Max(tips => Sideways(tips[legId], first));
            output.WriteLine(
                $"{id}: {legId} moved at most {farthest.Meters:F4} m sideways over {reached.Count} tip sets.");
            Assert.True(farthest <= LargestSideways, $"{id}: {legId} moved {farthest.Meters:F4} m sideways.");
        }
    }

    static Length Sideways(Xyz a, Xyz b) => (a - b with { Z = a.Z }).Length;

    // An echo Mayday sitting on its belly and a stand-up through its commander. Its planner is ticked by the clock if it
    // is a simulated one, and started otherwise.
    sealed class EchoRobot : IDisposable
    {
        internal EchoRobot(TimeProvider timeProvider)
        {
            var echo = MaydayTestObjectMother.CreateEchoStructureWithDefaultMap();
            echo.SetPostureForAllLegs(Timed<MaydayLegPosture>.Passed(MaydayLegPosture.Sitting));
            Structure = new RecordingMaydayStructure(echo);
            Planner = MaydayTestObjectMother.CreatePlannerWithDefaultMap(Structure, timeProvider);
            if (timeProvider is SimulatedClock clock)
                clock.Ticked += Planner.TickOnce;
            else
                Planner.Start(_plannerLoop.Token);
            StandUpSitDown = new StandUpSitDown(
                new DefaultMaydayDirectMotionCommander(Structure, Planner), Planner, timeProvider);
            Cancellation.CancelAfter(MaxWait);
        }

        readonly CancellationTokenSource _plannerLoop = new();

        internal RecordingMaydayStructure Structure { get; }
        internal TrackingMaydayMotionPlanner Planner { get; }
        internal StandUpSitDown StandUpSitDown { get; }
        internal CancellationTokenSource Cancellation { get; } = new();

        public void Dispose()
        {
            _plannerLoop.Cancel();
            _plannerLoop.Dispose();
            Cancellation.Dispose();
        }
    }
}
