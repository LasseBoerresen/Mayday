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
/// stay where the joints put them, no neighbours swing together, every target lies in its leg's hard region, no joint
/// turns too fast, the feet settle home at zero twist, the planner turns idle after its goal is cleared, a goal that is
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

    // P6: the joint speed limit over one tick.
    static readonly Angle LargestTurnPerTick = JointLimits.Defaults.SpeedMax * Tick;

    // P13.
    const int MostLookupsPerTick = 1000;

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
        // Sway's wake-up through the commander: sitting, the standing joint angles, then every tip on its footprint.
        var walk = new EchoWalk(sittingFirst: true);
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
        var farthest = walk.Observations.Max(o =>
            (o.Status.AppliedLean.IfNone(Transform.Zero).Xyz - Motion.StandingStill.Lean.Xyz).Length.Centimeters);
        Assert.True(farthest > 1, $"The body shifted at most {farthest:F2} cm while swaying.");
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

    // One tick as the test saw it: the planner's status and the echo joints after it, and the targets it sent.
    sealed record Observation(
        MaydayPlannerStatus Status,
        MaydayStructureSet<MaydayLegPosture> Postures,
        MaydayStructureSet<Xyz> Tips,
        Option<MaydayStructureSet<Xyz>> SentTargets);

    // An echo robot standing on its footprints, a planner that was not started, and what each tick did.
    sealed class EchoWalk
    {
        readonly int _sentBefore;

        internal EchoWalk(bool sittingFirst = false)
        {
            var echo = MaydayTestObjectMother.CreateEchoStructureWithDefaultMap();
            if (sittingFirst)
                echo.SetPostureForAllLegs(Timed<MaydayLegPosture>.Passed(MaydayLegPosture.Sitting));
            MaydayTestObjectMother.StandAtFootprints(echo, Motion.StandingStill);
            Structure = new RecordingMaydayStructure(echo);
            Planner = MaydayTestObjectMother.CreatePlannerWithDefaultMap(Structure, Clock);
            Ticks = new WalkingGoalRenewer(Planner, Clock);
            _sentBefore = Structure.SentTips.Count;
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

        internal string Summary(string id, int walked)
        {
            var lifts = Observations.Zip(Observations.Skip(1))
                .Sum(p => MaydayLegId.AllLegIds.Count(l => PhaseOf(p.First, l) == Phase.Grounded
                    && PhaseOf(p.Second, l) == Phase.Swinging));
            var last = Observations[walked - 1].Status;
            var blocked = Observations.SelectMany(o => LegsOf(o))
                .GroupBy(l => l.BlockedBy).Select(g => $"{g.Key} {g.Count()}");
            return $"{id}: {lifts} lifts; pose after the walk {last.Pose.Xyz}, yaw {YawOf(last.Pose).Revolutions:F4} rev; "
                + $"achieved {last.AchievedTwist.Xyz.X.CentimetersPerSecond:F3}, "
                + $"{last.AchievedTwist.Xyz.Y.CentimetersPerSecond:F3} cm/s, "
                + $"{last.AchievedTwist.Rpy.Y.RevolutionsPerSecond:F4} rev/s; "
                + $"most lookups {Observations.Max(o => o.Status.PostureLookups)}; blocked: {string.Join(", ", blocked)}";
        }

        // P1, P2, P4 to P7 and P13 on every tick.
        internal void AssertEveryTickProperty(string id)
        {
            foreach (var (o, i) in Observations.Select((o, i) => (o, i)))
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

                var previous = Observations[i - 1];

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

        // P10: every foot within the settle tolerance of its footprint.
        internal void AssertFeetHome(string id, Observation observation)
        {
            var legs = LegsOf(observation);
            foreach (var legId in MaydayLegId.AllLegIds)
            {
                var footprint = Stance.GetFootprintInGroundFrameFor(legId, Motion.StandingStill.StanceRadius);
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

    static Angle YawOf(Transform pose) => pose.Q.Angle * Math.Sign(pose.Q.Axis.Z == 0 ? 1 : pose.Q.Axis.Z);

    // How far a joint turns between two angles, the short way round.
    static Angle Turn(Angle from, Angle to)
    {
        var turn = (to - from).Revolutions;
        return Angle.FromRevolutions(Math.Abs(turn - Math.Round(turn)));
    }
}
