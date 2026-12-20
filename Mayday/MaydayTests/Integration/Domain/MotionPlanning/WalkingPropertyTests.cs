using JetBrains.Annotations;
using LanguageExt;
using Mayday.Behaviors.Internal;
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
using static LanguageExt.Prelude;
using static Mayday.Domain.MotionPlanning.MaydayPlannerStatus;
using Length = UnitsNet.Length;
using MaydayTestObjectMother = MaydayTests.Integration.Domain.Base.TestObjectMother;

namespace MaydayTests.Integration.Domain.MotionPlanning;

/// <summary>
/// Walks the planner on echo joints with the robot's default posture map, tick by tick under a fake clock, and checks
/// the properties every walk must keep (MAY-121 design, Verification Plan): the grounded feet hold their shape and
/// stay where the joints put them, the centre of mass stays inside their support, no neighbours swing together, every
/// target lies in its leg's hard region, no joint turns too fast, the body keeps up with the commanded twist, the feet
/// settle home at zero twist, the planner turns idle after its goal is cleared and its feet are down, a goal that is
/// not renewed stops the body, no tick looks up too many postures, and the dead-reckoned pose follows the twist.
/// </summary>
[TestSubject(typeof(TrackingMaydayMotionPlanner))]
public class WalkingPropertyTests(ITestOutputHelper output)
{
    static readonly WalkingParameters Parameters = WalkingParameters.Default;
    static readonly TimeSpan Tick = TrackingMaydayMotionPlanner.Tick;
    static readonly TimeSpan WalkDuration = TimeSpan.FromSeconds(60);
    static readonly TimeSpan SettleDuration = TimeSpan.FromSeconds(8);

    static readonly LegRegions Regions =
        LegRegions.For(new PostureMapLegReach(MaydayTestObjectMother.DefaultLegPostureByPositionMap));

    // P1: rigid motions in double keep distances to rounding.
    static readonly Length ShapeTolerance = Length.FromMicrometers(1);

    // P2: the posture map's accuracy of about 1 cm, plus rounding across cells.
    static readonly Length TipTolerance = Length.FromCentimeters(1.2);

    // P3: half the walking core's stability margin, which it keeps over every planned swing.
    static readonly Length LeastStabilityMargin = Length.FromCentimeters(1.5);

    // P8: the share of the commanded twist the body keeps up over every window, after the ramp up.
    const double LeastKeptShare = 0.5;
    static readonly TimeSpan KeptShareWindow = TimeSpan.FromSeconds(2);
    static readonly TimeSpan RampUp = TimeSpan.FromSeconds(1);

    // P6: the joint speed limit over one tick.
    static readonly Angle LargestTurnPerTick = JointLimits.Defaults.SpeedMax * Tick;

    // P13.
    const int MostLookupsPerTick = 1000;

    // Sway with twist and width: long enough for its pose to drift, were it to.
    static readonly TimeSpan SwayDuration = TimeSpan.FromMinutes(3);

    // Sway steps when it runs: a lift or more per leg per minute, at the least.
    const int LeastSwayLifts = 18;

    // But slightly: about one step per leg per 5 s sway target, at most 13 lifts per leg per minute. At the 0.215 m
    // stance (MAY-167) each foot has about half the room to step it had at 0.2675 m, so its steps are shorter: the
    // sway made 201 lifts at 0.2675 m and 218 at 0.215 m.
    const int MostSwayLifts = 6 * 13 * 3;

    // Sway turns the body, at a fifth of its turn cap at least.
    static readonly RotationalSpeed LeastSwayTurnRate = SwayStep.MaxTurnRate / 5;

    // The manual walking sequence: the share of each move's expected move and turn its pose change may miss by, and
    // the floors for a move expected not to move or turn. The walk to the left goes 0.271 m against a nominal
    // 0.300 m, slowed by the body-speed limit, so a change that shortens the walk further turns this red on purpose.
    const double ChangeTolerance = 0.1;
    static readonly Length LeastAllowedMoveError = Length.FromMeters(0.001);
    static readonly Angle LeastAllowedTurnError = Angle.FromRevolutions(0.001);

    public static TheoryData<WalkInput> DataFor_GivenStandingRobot_WhenWalkingAMinuteAtTheCap_ThenEveryPropertyHolds() =>
        new()
        {
            new(Id: "forward", Twist: TwistOf(xCmPerS: 5)),
            new(Id: "backward", Twist: TwistOf(xCmPerS: -5)),
            new(Id: "sideways", Twist: TwistOf(yCmPerS: 5)),
            new(Id: "turn in place", Twist: TwistOf(yawRevPerS: 0.03)),
            new(Id: "mix", Twist: TwistOf(xCmPerS: 3, yCmPerS: -2, yawRevPerS: 0.02)),
        };

    [Theory]
    [MemberData(nameof(DataFor_GivenStandingRobot_WhenWalkingAMinuteAtTheCap_ThenEveryPropertyHolds))]
    public void GivenStandingRobot_WhenWalkingAMinuteAtTheCap_ThenEveryPropertyHolds(WalkInput input)
    {
        // Given
        var walk = new EchoWalk();
        var motion = Motion.StandingStill with { Twist = input.Twist };

        // When
        walk.Ticks.WalkFor(motion, WalkDuration, walk.Observe);
        var walked = walk.Observations.Count;
        walk.Ticks.WalkFor(Motion.StandingStill, SettleDuration, walk.Observe);
        walk.Planner.Goal = Option<Timed<Motion>>.None;
        walk.Ticks.TickFor(TimeSpan.FromSeconds(1), walk.Observe);

        // Then
        output.WriteLine(walk.Summary(input.Id, walked));
        walk.AssertEveryTickProperty(input.Id);
        walk.AssertNoLegLiftsWithinOneSwingOfLanding(input.Id, walk.Observations.Take(walked).ToList());
        walk.AssertTheBodyKeepsUp(input.Id, Capped(input.Twist), walk.Observations.Take(walked).ToList());
        walk.AssertFeetHome(input.Id, walk.Observations[walk.Observations.Count - 1 - (int)(1 / Tick.TotalSeconds)]);
        Assert.True(walk.Planner.Status.IsIdle, $"{input.Id}: not idle 1 s after the goal was cleared.");
        Assert.True(
            walk.Observations.Take(walked).Any(o => o.Status.Legs.Exists(l => l.Any(s => s.Phase == Phase.Swinging))),
            $"{input.Id}: no leg ever lifted.");
    }

    [Fact]
    public void GivenWalkingRobot_WhenTheGoalIsNoLongerRenewed_ThenTheTwistIsZeroWithinTheTimeoutAndARampAndTheLeanIsKept()
    {
        // Given
        var walk = new EchoWalk();
        var lean = new Transform(
            Motion.StandingStill.Lean.Xyz + new Xyz(0, 0, 0.01), Q.FromRpy(new Rpy(0, 0, 0)));
        walk.Ticks.WalkFor(Motion.StandingStill with { Twist = TwistOf(xCmPerS: 5), Lean = lean }, TimeSpan.FromSeconds(5));
        var lastRenewal = walk.Clock.GetUtcNow() - Tick;

        // When
        walk.Ticks.TickFor(TimeSpan.FromSeconds(2), walk.Observe);

        // Then
        // P12
        var stopped = lastRenewal + TimeSpan.FromSeconds(0.5) + Parameters.MinRampDuration + Tick;
        var afterStop = walk.Observations
            .Select((o, i) => (o, Time: lastRenewal + Tick * (i + 2)))
            .Where(t => t.Time >= stopped)
            .ToList();
        Assert.NotEmpty(afterStop);
        Assert.All(afterStop, t => Assert.Equal(0, t.o.Status.AchievedTwist.Xyz.X.MetersPerSecond));
        Assert.All(afterStop, t => Assert.True(t.o.Status.TimedOut, "The status does not report the timeout."));
        Assert.All(afterStop, t => Assert.Equal(Some(lean), t.o.Status.CommandedLean));
        walk.AssertEveryTickProperty("timed out");
    }

    [Fact]
    public void GivenStandingRobot_WhenWalkingForwardTenSeconds_ThenThePoseIsTheSummedAchievedTwist()
    {
        // Given
        var walk = new EchoWalk();

        // When
        walk.Ticks.WalkFor(Motion.StandingStill with { Twist = TwistOf(xCmPerS: 5) }, TimeSpan.FromSeconds(10), walk.Observe);

        // Then
        // P14
        var summed = walk.Observations.Sum(o => o.Status.AchievedTwist.Xyz.X.MetersPerSecond * Tick.TotalSeconds);
        var pose = walk.Planner.Status.Pose;
        Assert.True(summed > 0, "The body did not move forward.");
        Assert.True(
            Math.Abs(pose.Xyz.X.Meters - summed) <= 0.01 * summed,
            $"Pose x {pose.Xyz.X.Centimeters:F3} cm, summed twist {summed * 100:F3} cm.");
        Assert.True(pose.Q.Angle.Revolutions < 1e-4, $"The pose yawed {pose.Q.Angle.Revolutions} rev.");
    }

    [Fact]
    public void GivenSwaysWakeUp_WhenSwayingAMinuteAtZeroTwist_ThenTheBodyLeansAndEveryPropertyHolds()
    {
        // Given
        // Sway's stand-up: sitting, every tip in the air over its footprint, then the planner raises the body.
        var walk = new EchoWalk(standingUp: true);
        var risen = walk.Observations.Count;
        var random = new Random(121);
        var swayPeriod = TimeSpan.FromSeconds(2);

        // When
        for (var elapsed = TimeSpan.Zero; elapsed < WalkDuration; elapsed += swayPeriod)
        {
            walk.Planner.Goal = walk.Clock.ScheduleIn(
                Motion.StandingStill with { Lean = SwayStep.RandomTarget(random, ReachBudget.Measured) },
                swayPeriod);
            walk.Ticks.TickFor(swayPeriod, walk.Observe);
        }

        // Then
        walk.AssertEveryTickProperty("sway");
        walk.AssertFeetHome("sway", walk.Observations[^1]);
        // From the standing lean the stand-up ends at, so the rise itself does not count as swaying.
        var farthest = walk.Observations.Skip(risen).Max(o =>
            (o.Status.AppliedLean.IfNone(Transform.Zero).Xyz - Motion.StandingStill.Lean.Xyz).Length);
        Assert.True(
            farthest > Length.FromMeters(0.01), $"The body shifted at most {farthest.Meters:F4} m while swaying.");
    }

    [Fact]
    public void GivenSwaysWakeUp_WhenSwayingThreeMinutesWithTwistAndWidth_ThenItStepsEveryPropertyHoldsAndThePoseStaysNear()
    {
        // Given
        // Sway's stand-up, then sway's goals, renewed as often as sway renews them.
        var walk = new EchoWalk(standingUp: true);
        var risen = walk.Observations.Count;
        var goals = new SwayGoals(new Random(166), ReachBudget.Measured);
        List<Length> widths = [];

        // When
        for (var elapsed = TimeSpan.Zero; elapsed < SwayDuration; elapsed += SwayGoals.RenewalInterval)
        {
            var next = goals.Next(walk.Clock.GetUtcNow(), walk.Planner.Status.Pose);
            walk.Planner.Goal = next.Goal;
            widths.Add(next.Target.StanceRadius);
            walk.Ticks.TickFor(SwayGoals.RenewalInterval, walk.Observe);
        }

        var swayed = walk.Observations.Count;
        walk.Ticks.WalkFor(Motion.StandingStill, SettleDuration, walk.Observe);

        // Then
        output.WriteLine(walk.Summary("sway with twist and width", swayed));
        walk.AssertEveryTickProperty("sway with twist and width");
        walk.AssertFeetHome("sway with twist and width", walk.Observations[^1]);
        var poses = walk.Observations.Take(swayed).Select(o => o.Status.Pose).ToList();
        var farthestShift = poses.Select(ShiftOf).Max();
        var farthestTurn = poses.Select(p => p.Q.Angle).Max();
        var fastestTurn = walk.Observations.Take(swayed).Select(o => o.Status.AchievedTwist.Rpy.Y.Abs()).Max();
        output.WriteLine(
            $"Farthest from the start: {farthestShift.Centimeters:F2} cm, {farthestTurn.Revolutions:F4} rev; "
            + $"widths {widths.Min().Centimeters:F2} to {widths.Max().Centimeters:F2} cm.");
        Assert.True(
            farthestShift <= SwayStep.MaxBodyShift,
            $"The body drifted {farthestShift.Centimeters:F2} cm from where the sway started.");
        Assert.True(
            farthestTurn <= SwayStep.MaxBodyTurn,
            $"The body turned {farthestTurn.Revolutions:F4} rev from where the sway started.");
        Assert.All(walk.Observations.Take(swayed), o => Assert.False(o.Status.TimedOut, "A sway goal timed out."));
        Assert.True(fastestTurn > LeastSwayTurnRate, "The body never turned.");
        // From the default footprints the stand-up ends at, so its steps in from the rise width do not count.
        var lifts = walk.Lifts(walk.Observations.Take(swayed).Skip(risen).ToList());
        Assert.True(lifts >= LeastSwayLifts, $"Only {lifts} lifts while swaying.");
        Assert.True(lifts <= MostSwayLifts, $"{lifts} lifts while swaying, more than {MostSwayLifts}.");
    }

    [Fact]
    public void GivenStandingRobot_WhenTheTwistChangesDirectionEverySecond_ThenEveryPropertyHoldsAndTheFeetSettleHome()
    {
        // Given
        var walk = new EchoWalk();
        Twist[] twists =
        [
            TwistOf(xCmPerS: 5), TwistOf(yCmPerS: 5), TwistOf(xCmPerS: -5), TwistOf(yawRevPerS: -0.03),
            TwistOf(yCmPerS: -5), TwistOf(xCmPerS: 3, yCmPerS: 4, yawRevPerS: 0.02),
        ];

        // When
        for (var second = 0; second < 30; second++)
            walk.Ticks.WalkFor(
                Motion.StandingStill with { Twist = twists[second % twists.Length] }, TimeSpan.FromSeconds(1), walk.Observe);
        walk.Ticks.WalkFor(Motion.StandingStill, SettleDuration, walk.Observe);

        // Then
        walk.AssertEveryTickProperty("changing direction");
        walk.AssertFeetHome("changing direction", walk.Observations[^1]);
    }

    [Fact]
    public void GivenWalkingRobotWithALegInTheAir_WhenTheGoalIsCleared_ThenItLandsBeforeThePlannerTurnsIdle()
    {
        // Given
        var walk = new EchoWalk();
        var motion = Motion.StandingStill with { Twist = TwistOf(xCmPerS: 5) };
        walk.Ticks.WalkFor(motion, TimeSpan.FromSeconds(2));
        while (!walk.Planner.Status.Legs.Exists(l => l.Any(s => s.Phase == Phase.Swinging)))
            walk.Ticks.WalkFor(motion, Tick);

        // When
        walk.Planner.Goal = Option<Timed<Motion>>.None;
        walk.Ticks.TickFor(TimeSpan.FromSeconds(3), walk.Observe);

        // Then
        var firstIdle = walk.Observations.FindIndex(o => o.Status.IsIdle);
        Assert.True(firstIdle > 0, "The planner turned idle at once, with a leg in the air.");
        var lean = walk.Observations[firstIdle - 1].Status.AppliedLean.IfNone(Transform.Zero);
        Assert.All(MaydayLegId.AllLegIds, l => Assert.True(
            Math.Abs((lean + Transform.FromXyz(walk.Observations[firstIdle].Tips[l])).Xyz.Z.Meters) <= TipTolerance.Meters,
            $"{l}'s tip is off the ground when the planner turns idle."));
        walk.AssertEveryTickProperty("stopping", walk.Observations.Take(firstIdle).ToList());
    }

    [Fact]
    public void GivenWalkingRobot_WhenTheGoalLeansEveryTwoSeconds_ThenTheBodyLeansAndEveryPropertyHolds()
    {
        // Given
        var walk = new EchoWalk();
        var random = new Random(121);
        var period = TimeSpan.FromSeconds(2);

        // When
        for (var elapsed = TimeSpan.Zero; elapsed < WalkDuration; elapsed += period)
        {
            var motion = Motion.StandingStill with
            {
                Twist = TwistOf(xCmPerS: 5), Lean = SwayStep.RandomTarget(random, ReachBudget.Measured),
            };
            walk.Ticks.WalkFor(motion, period, walk.Observe);
        }

        // Then
        walk.AssertEveryTickProperty("leaning while walking");
        var farthest = walk.Observations.Max(o =>
            (o.Status.AppliedLean.IfNone(Transform.Zero).Xyz - Motion.StandingStill.Lean.Xyz).Length.Centimeters);
        Assert.True(farthest > 1, $"The body shifted at most {farthest:F2} cm while walking.");
    }

    [Fact]
    public void GivenStandingRobot_WhenTheWidthChangesToEachEndOfTheRange_ThenTheFeetStepToItsFootprintsAndEveryPropertyHolds()
    {
        // Given
        var walk = new EchoWalk();
        var (least, greatest) = Parameters.StanceWidthRange;

        // When
        walk.Ticks.WalkFor(Motion.StandingStill with { StanceRadius = greatest }, SettleDuration, walk.Observe);
        var widened = walk.Observations[^1];
        walk.Ticks.WalkFor(Motion.StandingStill with { StanceRadius = least }, SettleDuration, walk.Observe);
        var narrowed = walk.Observations[^1];

        // Then
        walk.AssertEveryTickProperty("changing width standing");
        walk.AssertFeetHome("widened", widened, greatest);
        walk.AssertFeetHome("narrowed", narrowed, least);
        Assert.All(walk.Observations, o => Assert.False(o.Status.WidthClamped, "A width inside the range was clamped."));
    }

    [Fact]
    public void GivenWalkingRobot_WhenTheWidthChangesMidWalk_ThenEveryPropertyHoldsAndTheFeetSettleOnTheNewFootprints()
    {
        // Given
        var walk = new EchoWalk();
        var (least, greatest) = Parameters.StanceWidthRange;
        var forward = Motion.StandingStill with { Twist = TwistOf(xCmPerS: 5) };
        walk.Ticks.WalkFor(forward, TimeSpan.FromSeconds(5), walk.Observe);

        // When
        walk.Ticks.WalkFor(forward with { StanceRadius = least }, TimeSpan.FromSeconds(10), walk.Observe);
        walk.Ticks.WalkFor(forward with { StanceRadius = greatest }, TimeSpan.FromSeconds(10), walk.Observe);
        walk.Ticks.WalkFor(Motion.StandingStill with { StanceRadius = greatest }, SettleDuration, walk.Observe);

        // Then
        output.WriteLine(walk.Summary("changing width walking", walk.Observations.Count));
        walk.AssertEveryTickProperty("changing width walking");
        walk.AssertFeetHome("changing width walking", walk.Observations[^1], greatest);
    }

    [Fact]
    public void GivenStandingRobot_WhenTheGoalsWidthIsOutsideTheRange_ThenItIsClampedReportedAndTheFeetStepToTheNearestEnd()
    {
        // Given
        var walk = new EchoWalk();
        var tooWide = Parameters.StanceWidthRange.Max * 1.5;

        // When
        walk.Ticks.WalkFor(Motion.StandingStill with { StanceRadius = tooWide }, SettleDuration, walk.Observe);

        // Then
        Assert.All(walk.Observations, o =>
        {
            Assert.True(o.Status.WidthClamped, "The status does not report the clamp.");
            Assert.Equal(Some(tooWide), o.Status.CommandedStanceWidth);
            Assert.Equal(Some(Parameters.StanceWidthRange.Max), o.Status.AppliedStanceWidth);
        });
        walk.AssertEveryTickProperty("too wide");
        walk.AssertFeetHome("too wide", walk.Observations[^1], Parameters.StanceWidthRange.Max);
    }

    [Fact]
    public void GivenSittingRobot_WhenWalkingTheManualWalkingSequence_ThenEveryPropertyHoldsAndEachMoveGoesItsExpectedWay()
    {
        // Given
        // The manual test's stand-up: sitting, every tip in the air over its footprint, then the planner raises the
        // body.
        var walk = new EchoWalk(standingUp: true);
        List<(WalkingMove Move, Transform Change, Observation Settled)> walked = [];

        // When
        foreach (var move in WalkingSequence.Moves)
        {
            var before = walk.Planner.Status.Pose;
            walk.Ticks.WalkFor(move.Motion, WalkingSequence.MoveDuration, walk.Observe);
            walk.Ticks.WalkFor(move.Settled, WalkingSequence.SettleDuration, walk.Observe);
            walked.Add((move, walk.Planner.Status.Pose - before, walk.Observations[^1]));
        }

        // Then
        foreach (var (move, change, _) in walked)
            output.WriteLine(
                $"{move}: moved {change.Xyz} m, turned {YawOf(change).Revolutions:F4} rev; expected "
                + $"{move.ExpectedChange.Xyz} m, {YawOf(move.ExpectedChange).Revolutions:F4} rev.");
        walk.AssertEveryTickProperty("manual walking sequence");
        foreach (var (move, change, settled) in walked)
        {
            AssertChangeIsNear(move, change);
            walk.AssertFeetHome(move.Id, settled, move.Motion.StanceRadius);
        }
    }

    // Each move's pose change lies within a share of its expected move and turn; the floors stand for a move expected
    // not to move or turn at all.
    static void AssertChangeIsNear(WalkingMove move, Transform change)
    {
        var expected = move.ExpectedChange;
        var moveError = (change.Xyz - expected.Xyz).Length;
        var allowedMoveError = Length.FromMeters(Math.Max(
            ChangeTolerance * expected.Xyz.Length.Meters, LeastAllowedMoveError.Meters));
        Assert.True(
            moveError <= allowedMoveError,
            $"{move.Id}: moved {change.Xyz} m, {moveError.Meters:F4} m from the expected {expected.Xyz} m.");

        var turnError = (change - expected).Q.Angle;
        var allowedTurnError = Angle.FromRevolutions(Math.Max(
            ChangeTolerance * expected.Q.Angle.Revolutions, LeastAllowedTurnError.Revolutions));
        Assert.True(
            turnError <= allowedTurnError,
            $"{move.Id}: turned {YawOf(change).Revolutions:F4} rev, {turnError.Revolutions:F4} rev from the expected "
            + $"{YawOf(expected).Revolutions:F4} rev.");
    }

    public record WalkInput(TestId Id, Twist Twist)
    {
        public override string ToString() => Id;
    }

    static Twist TwistOf(double xCmPerS = 0, double yCmPerS = 0, double yawRevPerS = 0) =>
        new(
            new XyzSpeed(
                Speed.FromCentimetersPerSecond(xCmPerS), Speed.FromCentimetersPerSecond(yCmPerS), Speed.Zero),
            new RpySpeed(RotationalSpeed.Zero, RotationalSpeed.Zero, RotationalSpeed.FromRevolutionsPerSecond(yawRevPerS)));

    // The twist the walking core walks toward: scaled down as a whole to the fastest walk and turn.
    static Twist Capped(Twist twist)
    {
        var speed = Math.Sqrt(Math.Pow(twist.Xyz.X.MetersPerSecond, 2) + Math.Pow(twist.Xyz.Y.MetersPerSecond, 2));
        var turn = Math.Abs(twist.Rpy.Y.RadiansPerSecond);
        var scale = Math.Min(
            1,
            Math.Min(
                speed > 0 ? Parameters.MaxSpeed.MetersPerSecond / speed : 1,
                turn > 0 ? Parameters.MaxTurnRate.RadiansPerSecond / turn : 1));
        return new Twist(
            new XyzSpeed(twist.Xyz.X * scale, twist.Xyz.Y * scale, Speed.Zero),
            new RpySpeed(RotationalSpeed.Zero, RotationalSpeed.Zero, twist.Rpy.Y * scale));
    }

    // One tick as the test saw it: the planner's status and the echo joints after it, and the targets it sent.
    sealed record Observation(
        MaydayPlannerStatus Status,
        MaydayStructureSet<MaydayLegPosture> Postures,
        MaydayStructureSet<Xyz> Tips,
        Option<MaydayStructureSet<Xyz>> SentTargets);

    // An echo robot standing on its footprints, a planner that was not started, and what each tick did.
    sealed class EchoWalk
    {
        // Standing at the width StandUpSitDown raises the body at.
        static readonly Motion AtRiseWidth =
            Motion.StandingStill with { StanceRadius = StandUpSitDown.RiseStanceRadius };

        readonly int _sentBefore;

        internal EchoWalk(bool standingUp = false)
        {
            var echo = MaydayTestObjectMother.CreateEchoStructureWithDefaultMap();
            if (standingUp)
            {
                echo.SetPostureForAllLegs(Timed<MaydayLegPosture>.Passed(MaydayLegPosture.Sitting));
                echo.MoveTipsTo(Timed<MaydayStructureSet<Xyz>>.Passed(Stance.GetTipPositionsInThoraxFrameFor(
                    AtRiseWidth with
                    {
                        Lean = Transform.FromXyz(new Xyz(Length.Zero, Length.Zero, StandUpSitDown.HoverDepth)),
                    })));
            }
            else
                MaydayTestObjectMother.StandAtFootprints(echo, Motion.StandingStill);

            Structure = new RecordingMaydayStructure(echo);
            Planner = MaydayTestObjectMother.CreatePlannerWithDefaultMap(Structure, Clock);
            Ticks = new WalkingGoalRenewer(Planner, Clock);
            _sentBefore = Structure.SentTips.Count;
            if (standingUp)
            {
                // As StandUpSitDown raises the body at the rise width once the planner takes over, then steps the
                // feet in to the default width; observed, so every property holds through the rise and the steps.
                Planner.Goal = Clock.ScheduleIn(AtRiseWidth, StandUpSitDown.RiseDuration);
                Ticks.TickFor(StandUpSitDown.RiseDuration + TimeSpan.FromSeconds(1), Observe);
                Planner.Goal = Clock.ScheduleIn(Motion.StandingStill, StandUpSitDown.MoveDuration);
                Ticks.TickFor(SettleDuration, Observe);
            }
        }

        internal FakeTimeProvider Clock { get; } = new();
        internal RecordingMaydayStructure Structure { get; }
        internal TrackingMaydayMotionPlanner Planner { get; }
        internal WalkingGoalRenewer Ticks { get; }
        internal List<Observation> Observations { get; } = [];
        int _sentSeen;

        internal void Observe()
        {
            var sent = Structure.SentTips.Count > _sentBefore + _sentSeen
                ? Some(Structure.SentTips[^1].Target)
                : None;
            _sentSeen = Structure.SentTips.Count - _sentBefore;
            Observations.Add(new Observation(
                Planner.Status, Structure.GetPostures(), Structure.GetPositionsOf(LinkName.Tip), sent));
        }

        // How many times a leg lifted.
        internal int Lifts(IReadOnlyList<Observation> observations) =>
            observations.Zip(observations.Skip(1))
                .Sum(p => MaydayLegId.AllLegIds.Count(l => PhaseOf(p.First, l) == Phase.Grounded
                    && PhaseOf(p.Second, l) == Phase.Swinging));

        internal string Summary(string id, int walked)
        {
            var lifts = Lifts(Observations);
            var last = Observations[walked - 1].Status;
            var blocked = Observations.SelectMany(o => LegsOf(o))
                .GroupBy(l => l.BlockedBy).Select(g => $"{g.Key} {g.Count()}");
            return $"{id}: {lifts} lifts; pose after the walk {last.Pose.Xyz}, yaw {YawOf(last.Pose).Revolutions:F4} rev; "
                + $"achieved {last.AchievedTwist.Xyz.X.CentimetersPerSecond:F3}, "
                + $"{last.AchievedTwist.Xyz.Y.CentimetersPerSecond:F3} cm/s, "
                + $"{last.AchievedTwist.Rpy.Y.RevolutionsPerSecond:F4} rev/s; "
                + $"most lookups {Observations.Max(o => o.Status.PostureLookups)}; blocked: {string.Join(", ", blocked)}";
        }

        // P1 to P7 and P13 on every tick.
        internal void AssertEveryTickProperty(string id) => AssertEveryTickProperty(id, Observations);

        internal void AssertEveryTickProperty(string id, IReadOnlyList<Observation> observations)
        {
            foreach (var (o, i) in observations.Select((o, i) => (o, i)))
            {
                var tick = $"{id}, tick {i}";
                var legs = LegsOf(o);
                var lean = o.Status.AppliedLean.IfNone(() => throw new InvalidOperationException($"{tick}: no lean."));

                // P2
                foreach (var legId in GroundedLegs(o))
                {
                    var expected = (Transform.FromXyz(legs[legId].GroundPosition) - lean).Xyz;
                    TestObjectFactory.AssertXyzEqual($"{tick}, {legId}: P2", expected, o.Tips[legId], TipTolerance);
                }

                // P3
                var margin = SupportArea.Of(GroundedLegs(o).Select(l => legs[l].GroundPosition))
                    .SignedDistance(Stability.CenterOfMass(lean, Parameters));
                Assert.True(
                    margin >= LeastStabilityMargin,
                    $"{tick}: P3, the centre of mass is {margin.Centimeters:F2} cm inside the support.");

                // P4
                foreach (var (a, b) in Neighbours)
                    Assert.False(
                        legs[a].Phase == Phase.Swinging && legs[b].Phase == Phase.Swinging,
                        $"{tick}: P4, neighbours {a} and {b} swing together.");

                // P5
                o.SentTargets.IfSome(targets =>
                {
                    foreach (var legId in MaydayLegId.AllLegIds)
                        Assert.True(
                            Regions.InHard(legId, targets[legId].ViewedFrom(legId)),
                            $"{tick}: P5, {legId}'s target {targets[legId]} is outside its hard region.");
                });

                // P7
                Assert.True(
                    legs.All(l => !l.OutsideHardRegion),
                    $"{tick}: P7, a leg is flagged outside its hard region.");

                // P13
                Assert.True(
                    o.Status.PostureLookups <= MostLookupsPerTick,
                    $"{tick}: P13, {o.Status.PostureLookups} posture lookups.");

                if (i == 0)
                    continue;

                var previous = observations[i - 1];

                // P1
                var bothTicks = GroundedLegs(o).Intersect(GroundedLegs(previous)).ToList();
                foreach (var a in bothTicks)
                foreach (var b in bothTicks.Where(b => b.CompareTo(a) > 0))
                {
                    var now = (legs[a].GroundPosition - legs[b].GroundPosition).Length;
                    var before = (LegsOf(previous)[a].GroundPosition - LegsOf(previous)[b].GroundPosition).Length;
                    Assert.True(
                        Math.Abs((now - before).Meters) <= ShapeTolerance.Meters,
                        $"{tick}: P1, {a} to {b} changed by {(now - before).Micrometers:F3} µm.");
                }

                // P6
                foreach (var legId in MaydayLegId.AllLegIds)
                {
                    var (from, to) = (previous.Postures[legId], o.Postures[legId]);
                    var turn = new[]
                    {
                        Turn(from.CoxaAngle, to.CoxaAngle), Turn(from.FemurAngle, to.FemurAngle),
                        Turn(from.TibiaAngle, to.TibiaAngle),
                    }.Max();
                    Assert.True(
                        turn <= LargestTurnPerTick,
                        $"{tick}: P6, a joint of {legId} turned {turn.Revolutions:F4} rev in one tick.");
                }
            }
        }

        // P8: over every window after the ramp up, the body keeps up at least a share of the commanded twist, along
        // each of its walking and turning parts.
        internal void AssertTheBodyKeepsUp(string id, Twist commanded, IReadOnlyList<Observation> observations)
        {
            var window = (int)(KeptShareWindow / Tick);
            var walking = Math.Pow(commanded.Xyz.X.MetersPerSecond, 2) + Math.Pow(commanded.Xyz.Y.MetersPerSecond, 2);
            var turning = commanded.Rpy.Y.RadiansPerSecond;
            for (var start = (int)(RampUp / Tick); start + window <= observations.Count; start++)
            {
                var achieved = observations.Skip(start).Take(window).Select(o => o.Status.AchievedTwist).ToList();
                var x = achieved.Average(t => t.Xyz.X.MetersPerSecond);
                var y = achieved.Average(t => t.Xyz.Y.MetersPerSecond);
                var yaw = achieved.Average(t => t.Rpy.Y.RadiansPerSecond);
                if (walking > 0)
                {
                    var share = (x * commanded.Xyz.X.MetersPerSecond + y * commanded.Xyz.Y.MetersPerSecond) / walking;
                    Assert.True(share >= LeastKeptShare, $"{id}, ticks {start} on: P8, walked {share:P0} of the twist.");
                }

                if (turning != 0)
                    Assert.True(
                        yaw / turning >= LeastKeptShare,
                        $"{id}, ticks {start} on: P8, turned {yaw / turning:P0} of the twist.");
            }
        }

        // P9: at constant commanded twist, no leg lifts again within one swing duration of landing.
        internal void AssertNoLegLiftsWithinOneSwingOfLanding(string id, IReadOnlyList<Observation> observations)
        {
            foreach (var legId in MaydayLegId.AllLegIds)
            {
                var phases = observations.Select(o => PhaseOf(o, legId)).ToList();
                var swingTicks = 0;
                var groundedSinceLanding = int.MaxValue;
                for (var i = 1; i < phases.Count; i++)
                {
                    if (phases[i] == Phase.Swinging && phases[i - 1] == Phase.Grounded)
                        Assert.True(
                            groundedSinceLanding == int.MaxValue || groundedSinceLanding >= swingTicks,
                            $"{id}, tick {i}: P9, {legId} lifted {groundedSinceLanding} ticks after a "
                            + $"{swingTicks}-tick swing.");

                    if (phases[i] == Phase.Swinging)
                    {
                        swingTicks = phases[i - 1] == Phase.Swinging ? swingTicks + 1 : 1;
                        groundedSinceLanding = 0;
                    }
                    else if (phases[i - 1] == Phase.Swinging)
                        groundedSinceLanding = 1;
                    else if (groundedSinceLanding != int.MaxValue)
                        groundedSinceLanding++;
                }
            }
        }

        // P10: every foot within the settle tolerance of its footprint at the stance width, the default if none.
        internal void AssertFeetHome(string id, Observation observation, Length? stanceWidth = null)
        {
            var legs = LegsOf(observation);
            foreach (var legId in MaydayLegId.AllLegIds)
            {
                var footprint = Stance.GetFootprintInGroundFrameFor(
                    legId, stanceWidth ?? Motion.StandingStill.StanceRadius);
                var position = legs[legId].GroundPosition;
                var distance = Length.FromMeters(Math.Sqrt(
                    Math.Pow((position.X - footprint.X).Meters, 2) + Math.Pow((position.Y - footprint.Y).Meters, 2)));
                Assert.True(
                    legs[legId].Phase == Phase.Grounded && distance <= Parameters.SettleTolerance,
                    $"{id}: P10, {legId} is {legs[legId].Phase} {distance.Centimeters:F2} cm from home.");
            }
        }
    }

    // Around the body: each pair of legs that are neighbours.
    static readonly (MaydayLegId, MaydayLegId)[] Neighbours =
    [
        (MaydayLegId.LeftFront, MaydayLegId.LeftCenter), (MaydayLegId.LeftCenter, MaydayLegId.LeftBack),
        (MaydayLegId.LeftBack, MaydayLegId.RightBack), (MaydayLegId.RightBack, MaydayLegId.RightCenter),
        (MaydayLegId.RightCenter, MaydayLegId.RightFront), (MaydayLegId.RightFront, MaydayLegId.LeftFront),
    ];

    static MaydayStructureSet<LegStatus> LegsOf(Observation o) =>
        o.Status.Legs.IfNone(() => throw new InvalidOperationException("No legs in the status."));

    static Phase PhaseOf(Observation o, MaydayLegId legId) => LegsOf(o)[legId].Phase;

    static IEnumerable<MaydayLegId> GroundedLegs(Observation o) =>
        MaydayLegId.AllLegIds.Where(l => PhaseOf(o, l) == Phase.Grounded);

    static Length ShiftOf(Transform pose) =>
        Length.FromMeters(Math.Sqrt(Math.Pow(pose.Xyz.X.Meters, 2) + Math.Pow(pose.Xyz.Y.Meters, 2)));

    static Angle YawOf(Transform pose) => pose.Q.Angle * Math.Sign(pose.Q.Axis.Z == 0 ? 1 : pose.Q.Axis.Z);

    // How far a joint turns between two angles, the short way round.
    static Angle Turn(Angle from, Angle to)
    {
        var turn = (to - from).Revolutions;
        return Angle.FromRevolutions(Math.Abs(turn - Math.Round(turn)));
    }
}
