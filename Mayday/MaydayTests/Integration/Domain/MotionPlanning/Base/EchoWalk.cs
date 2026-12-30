using LanguageExt;
using Mayday.Domain;
using Mayday.Domain.Components;
using Mayday.Domain.MotionPlanning;
using Mayday.Domain.MotionPlanning.Internal.Gait;
using Microsoft.Extensions.Time.Testing;
using RobotDomain.Geometry;
using RobotDomain.Structures;
using RobotDomain.Time;
using TestSupport;
using UnitsNet;
using Xunit;
using static LanguageExt.Prelude;
using static Mayday.Domain.MotionPlanning.MaydayPlannerStatus;
using Length = UnitsNet.Length;
using MaydayTestObjectMother = MaydayTests.Integration.Domain.Base.TestObjectMother;

namespace MaydayTests.Integration.Domain.MotionPlanning.Base;

/// <summary>
/// An echo robot standing on its footprints with the robot's default posture map, a planner that was not started, and
/// what each tick did; and the properties every walk must keep (MAY-121 design, Verification Plan). A walk is
/// deterministic and shares nothing that changes with other walks, so walks may run in parallel.
/// </summary>
internal sealed class EchoWalk
{
    static readonly WalkingParameters Parameters = WalkingParameters.Default;
    static readonly TimeSpan Tick = TrackingMaydayMotionPlanner.Tick;

    /// <summary>Long enough for every foot to step home.</summary>
    internal static readonly TimeSpan SettleDuration = TimeSpan.FromSeconds(8);

    static readonly LegRegions Regions = MaydayTestObjectMother.DefaultLegRegions;

    // P1: rigid motions in double keep distances to rounding.
    static readonly Length ShapeTolerance = Length.FromMicrometers(1);

    // P2: the posture map's accuracy of about 1 cm, plus rounding across cells.
    internal static readonly Length TipTolerance = Length.FromCentimeters(1.2);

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

    // Long enough to step out, rise at the lean shift rate and step home.
    static readonly TimeSpan StandUpDuration = TimeSpan.FromSeconds(14);

    readonly int _sentBefore;

    // The feet of a robot that stands up start outside their hard regions.
    readonly bool _standsUp;

    internal EchoWalk(bool standingUp = false)
    {
        var echo = MaydayTestObjectMother.CreateEchoStructureWithDefaultMap();
        _standsUp = standingUp;
        if (standingUp)
            echo.SetPostureForAllLegs(Timed<MaydayLegPosture>.Passed(MaydayLegPosture.Sitting));
        else
            MaydayTestObjectMother.StandAtFootprints(echo, Motion.StandingStill);

        Structure = new RecordingMaydayStructure(echo);
        Planner = MaydayTestObjectMother.CreatePlannerWithDefaultMap(Structure, Clock);
        Ticks = new WalkingGoalRenewer(Planner, Clock);
        _sentBefore = Structure.SentTips.Count;
        if (standingUp)
        {
            // As sway stands up; observed, so every property holds through the steps out, the rise and the steps in.
            Planner.Goal = Clock.ScheduleIn(Motion.StandingStill, TimeSpan.Zero);
            Ticks.TickFor(StandUpDuration, Observe);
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

    /// <summary>How many times a leg lifted.</summary>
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

    /// <summary>
    /// P1 to P7, P13 and P15 (neighbouring legs keep <see cref="LegClearance.Least"/> apart) on every tick. While a robot stands up, P5 and P7 hold for each foot from when it first is in its
    /// hard region.
    /// </summary>
    internal void AssertEveryTickProperty(string id) => AssertEveryTickProperty(id, Observations);

    internal void AssertEveryTickProperty(string id, IReadOnlyList<Observation> observations)
    {
        // The feet P5 and P7 hold for.
        var entered = _standsUp ? [] : MaydayLegId.AllLegIds.ToHashSet();
        foreach (var (o, i) in observations.Select((o, i) => (o, i)))
        {
            var tick = $"{id}, tick {i}";
            entered.UnionWith(MaydayLegId.AllLegIds.Where(l => !LegsOf(o)[l].OutsideHardRegion));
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
                foreach (var legId in entered)
                    Assert.True(
                        Regions.InHard(legId, targets[legId].ViewedFrom(legId)),
                        $"{tick}: P5, {legId}'s target {targets[legId]} is outside its hard region.");
            });

            // P7
            Assert.True(
                entered.All(l => !legs[l].OutsideHardRegion),
                $"{tick}: P7, a leg is flagged outside its hard region.");

            // P15
            foreach (var (a, b) in Neighbours)
            {
                var apart = LegClearance.Between(a, legs[a].GroundPosition, b, legs[b].GroundPosition, lean);
                Assert.True(
                    apart >= LegClearance.Least, $"{tick}: P15, {a} and {b} are {apart.Meters:F3} m apart.");
            }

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

        Assert.True(entered.Count == MaydayLegId.AllLegIds.Count(), $"{id}: a foot never came into its hard region.");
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

    /// <summary>
    /// One tick as the test saw it: the planner's status and the echo joints after it, and the targets it sent.
    /// </summary>
    internal sealed record Observation(
        MaydayPlannerStatus Status,
        MaydayStructureSet<MaydayLegPosture> Postures,
        MaydayStructureSet<Xyz> Tips,
        Option<MaydayStructureSet<Xyz>> SentTargets);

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

    /// <summary>The twist that walks and turns the body this fast in its own frame.</summary>
    internal static Twist TwistOf(double xCmPerS = 0, double yCmPerS = 0, double yawRevPerS = 0) =>
        new(
            new XyzSpeed(
                Speed.FromCentimetersPerSecond(xCmPerS), Speed.FromCentimetersPerSecond(yCmPerS), Speed.Zero),
            new RpySpeed(RotationalSpeed.Zero, RotationalSpeed.Zero, RotationalSpeed.FromRevolutionsPerSecond(yawRevPerS)));

    /// <summary>How far the pose turns, positive counter-clockwise seen from above.</summary>
    internal static Angle YawOf(Transform pose) => pose.Q.Angle * Math.Sign(pose.Q.Axis.Z == 0 ? 1 : pose.Q.Axis.Z);

    // How far a joint turns between two angles, the short way round.
    static Angle Turn(Angle from, Angle to)
    {
        var turn = (to - from).Revolutions;
        return Angle.FromRevolutions(Math.Abs(turn - Math.Round(turn)));
    }
}
