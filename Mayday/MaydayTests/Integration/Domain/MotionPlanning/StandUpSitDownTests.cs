using JetBrains.Annotations;
using LanguageExt;
using Mayday.Domain;
using Mayday.Domain.MotionPlanning;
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
/// Stands an echo Mayday up and sits it down through a started planner on the real clock, and checks from the tips the
/// looked-up postures reach that no foot moves sideways while it may carry weight: the feet move only straight up and
/// down over their footprints, apart from the move through the air from sitting.
/// </summary>
// The planner ticks on the real clock, so these run without parallel tests (WallClockCollection).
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

    // How long the legs' regions take to build on the robot, during which the planner's first tick waits.
    static readonly TimeSpan RegionsBuildTime = TimeSpan.FromSeconds(12);

    // A rise over RiseDuration takes one tick per Tick; a tenth fewer allows for rounding and for the stand-up thread
    // renewing the goal a tick or two behind the clock. A goal already due when the planner takes over rises at the
    // full lean shift rate, in about 50.
    static readonly int LeastRiseTicks = (int)(StandUpSitDown.RiseDuration / Tick * 0.9);

    // Only guards against a body that never arrives.
    static readonly int MostRiseTicks = (int)(StandUpSitDown.RiseDuration / Tick * 3);

    // Within this of the standing height, the body has risen.
    static readonly Length LeanReached = Length.FromMeters(0.001);

    [Fact]
    public void GivenSittingEchoRobot_WhenStandUp_ThenTheFeetHoverOverTheirFootprintsAndStayThereWhileTheBodyRises()
    {
        // Given
        using var robot = new EchoRobot();

        // When
        robot.StandUpSitDown.StandUp(robot.Cancellation.Token);

        // Then
        Assert.True(robot.Planner.Goal.Exists(g => g.Target == Motion.StandingStill), "The standing goal is not set.");
        AssertAtLean(robot.Planner.Status, Motion.StandingStill.Lean);
        var reached = robot.Structure.ReachedTips;
        AssertTipsNear("hovering", HoverTips(), reached[0]);
        AssertTipsNear("standing", Stance.GetTipPositionsInThoraxFrameFor(Motion.StandingStill), reached[^1]);
        AssertNoFootMovesSideways("rising", reached);
    }

    [Fact]
    public void GivenAPlannerThatTakesOverLongAfterTheStandingGoalIsSet_WhenStandUp_ThenTheBodyRisesOverRiseDuration()
    {
        // Given
        // The planner is not started: the test ticks it on a fake clock and holds back its first tick for as long as
        // the legs' regions take to build on the robot, which a planner whose regions are cached never waits.
        FakeTimeProvider clock = new();
        var structure = MaydayTestObjectMother.CreateEchoStructureWithDefaultMap();
        structure.SetPostureForAllLegs(Timed<MaydayLegPosture>.Passed(MaydayLegPosture.Sitting));
        var planner = MaydayTestObjectMother.CreatePlannerWithDefaultMap(structure, clock);
        var standUpSitDown = new StandUpSitDown(
            new DefaultMaydayDirectMotionCommander(structure, planner), planner, clock);
        using CancellationTokenSource cancellation = new(MaxWait);
        var standing = Task.Run(() => standUpSitDown.StandUp(cancellation.Token));
        AdvanceUntil(clock, () => planner.Goal.IsSome, "The standing goal was never set.");
        var goalSet = clock.GetUtcNow();
        AdvanceUntil(clock, () => clock.GetUtcNow() - goalSet >= RegionsBuildTime, "The clock never got past the regions build.");
        // The stand-up renews the goal on its own thread; give it a moment to catch up with the clock.
        SpinWait.SpinUntil(
            () => planner.Goal.Exists(g => g.ArrivalTime >= clock.GetUtcNow() + StandUpSitDown.RiseDuration - Tick * 2),
            TimeSpan.FromSeconds(2));

        // When
        var ticks = 0;
        while (ticks < MostRiseTicks && !standing.IsCompleted)
        {
            clock.Advance(Tick);
            planner.TickOnce();
            ticks++;
            if (planner.Status.AppliedLean.Exists(lean => lean.Xyz.Z >= Motion.StandingStill.Lean.Xyz.Z - LeanReached))
                break;
        }

        // Then
        output.WriteLine($"The body rose over {ticks} ticks.");
        AssertAtLean(planner.Status, Motion.StandingStill.Lean);
        Assert.True(
            ticks >= LeastRiseTicks,
            $"The body rose over {ticks} ticks, not over {StandUpSitDown.RiseDuration} ({LeastRiseTicks} at least).");
        cancellation.Cancel();
        Assert.ThrowsAny<OperationCanceledException>(() => standing.WaitAsync(MaxWait).GetAwaiter().GetResult());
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
    public void GivenEchoRobotStandingAtANarrowerWidth_WhenSitDown_ThenTheBodyLowersOverFeetThatStayPutAndTheLegsSit()
    {
        // Given
        // The feet start off their default footprints, as after walking, so they first step home.
        using var robot = new EchoRobot();
        robot.StandUpSitDown.StandUp(robot.Cancellation.Token);
        robot.Planner.Goal = TimeProvider.ScheduleIn(
            Motion.StandingStill with { StanceRadius = Stance.DefaultStanceRadius * 0.9 }, TimeSpan.FromSeconds(1));
        Thread.Sleep(TimeSpan.FromSeconds(6));
        var sentBefore = robot.Structure.ReachedTips.Count;

        // When
        robot.StandUpSitDown.SitDown(robot.Cancellation.Token);

        // Then
        var reached = robot.Structure.ReachedTips.Skip(sentBefore).ToList();
        var firstDownAtHome = reached.FindIndex(tips => TipsAreNear(
            Stance.GetTipPositionsInThoraxFrameFor(Motion.StandingStill), tips));
        output.WriteLine($"{reached.Count} tip sets sent; the feet were home from set {firstDownAtHome}.");
        Assert.True(firstDownAtHome > 0, "The feet did not start off their default footprints, or never got there.");
        AssertNoFootMovesSideways("lowering", reached.Skip(firstDownAtHome).ToList());
        AssertTipsNear("landed", HoverTips(), reached[^1]);
        Assert.All(robot.Structure.GetPostures(), posture => Assert.Equal(MaydayLegPosture.Sitting, posture));
        Assert.True(robot.Planner.Status.IsIdle, "The planner is not idle after sitting down.");
        Assert.True(robot.Planner.Goal.IsNone, "A goal is left on the planner.");
    }

    [Fact]
    public void GivenEchoRobotThatStoodUpAndSatDown_WhenStandUp_ThenItStandsAgain()
    {
        // Given
        using var robot = new EchoRobot();
        robot.StandUpSitDown.StandUp(robot.Cancellation.Token);
        robot.StandUpSitDown.SitDown(robot.Cancellation.Token);
        var sentBefore = robot.Structure.ReachedTips.Count;

        // When
        robot.StandUpSitDown.StandUp(robot.Cancellation.Token);

        // Then
        AssertAtLean(robot.Planner.Status, Motion.StandingStill.Lean);
        var reached = robot.Structure.ReachedTips.Skip(sentBefore).ToList();
        AssertTipsNear("standing again", Stance.GetTipPositionsInThoraxFrameFor(Motion.StandingStill), reached[^1]);
        AssertNoFootMovesSideways("rising again", reached);
    }

    [Fact]
    public void GivenAStandUpStoppedBeforeThePlannerTookOver_WhenSitDown_ThenTheLegsSitAndNoGoalIsLeft()
    {
        // Given
        // The feet are on their way over their footprints, the belly carries the body, and the planner has the
        // standing goal but waits for the feet to arrive before it takes over.
        using var robot = new EchoRobot();
        robot.Structure.MoveTipsTo(TimeProvider.ScheduleIn(HoverTips(), TimeSpan.FromMinutes(10)));
        robot.Planner.Goal = TimeProvider.ScheduleIn(Motion.StandingStill, StandUpSitDown.RiseDuration);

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
        using var robot = new EchoRobot();
        var standing = Task.Run(() => robot.StandUpSitDown.StandUp(robot.Cancellation.Token));
        var partWayUp = Motion.StandingStill.Lean.Xyz.Z - Length.FromMeters(0.01);
        Assert.True(
            SpinWait.SpinUntil(
                () => !robot.Planner.Status.IsSeeding
                    && robot.Planner.Status.AppliedLean.Exists(lean => lean.Xyz.Z < partWayUp),
                MaxWait),
            "The body never started rising.");

        // When
        robot.Cancellation.Cancel();

        // Then
        Assert.ThrowsAny<OperationCanceledException>(() => standing.WaitAsync(MaxWait).GetAwaiter().GetResult());
        Assert.True(robot.Planner.Goal.IsNone, "The standing goal was left on the planner.");
        Assert.True(SpinWait.SpinUntil(() => robot.Planner.Status.IsIdle, MaxWait), "The planner did not turn idle.");
        using CancellationTokenSource sitDownCancellation = new(MaxWait);
        robot.StandUpSitDown.SitDown(sitDownCancellation.Token);
        Assert.All(robot.Structure.GetPostures(), posture => Assert.Equal(MaydayLegPosture.Sitting, posture));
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

    // Fine enough that the lowest tip between two samples is within a fraction of a millimetre of the sampled one.
    const int JointPathSamples = 100;

    // The first sample is Sitting itself; forward kinematics rounds it to well within this.
    static readonly Length RoundingTolerance = Length.FromMeters(0.0001);

    static MaydayLegPosture Between(MaydayLegPosture from, MaydayLegPosture to, double fraction) =>
        new(
            from.CoxaAngle + (to.CoxaAngle - from.CoxaAngle) * fraction,
            from.FemurAngle + (to.FemurAngle - from.FemurAngle) * fraction,
            from.TibiaAngle + (to.TibiaAngle - from.TibiaAngle) * fraction);

    // Advances the fake clock a tick at a time, letting the stand-up's thread run between ticks, until done.
    static void AdvanceUntil(FakeTimeProvider clock, Func<bool> done, string failure)
    {
        for (var tick = 0; tick < 10_000; tick++)
        {
            if (done())
                return;
            clock.Advance(Tick);
            Thread.Sleep(TimeSpan.FromMilliseconds(1));
        }

        Assert.Fail(failure);
    }

    static MaydayStructureSet<Xyz> HoverTips() =>
        Stance.GetTipPositionsInThoraxFrameFor(Motion.StandingStill with
        {
            Lean = Transform.FromXyz(new Xyz(Length.Zero, Length.Zero, StandUpSitDown.HoverDepth)),
        });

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

    // An echo Mayday sitting on its belly, its planner started on the real clock, and a stand-up through its commander.
    sealed class EchoRobot : IDisposable
    {
        internal EchoRobot()
        {
            var echo = MaydayTestObjectMother.CreateEchoStructureWithDefaultMap();
            echo.SetPostureForAllLegs(Timed<MaydayLegPosture>.Passed(MaydayLegPosture.Sitting));
            Structure = new RecordingMaydayStructure(echo);
            Planner = MaydayTestObjectMother.CreatePlannerWithDefaultMap(Structure, TimeProvider);
            Planner.Start(_plannerLoop.Token);
            StandUpSitDown = new StandUpSitDown(
                new DefaultMaydayDirectMotionCommander(Structure, Planner), Planner, TimeProvider);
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
