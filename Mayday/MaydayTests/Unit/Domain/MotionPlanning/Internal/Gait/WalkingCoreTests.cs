using JetBrains.Annotations;
using LanguageExt;
using Mayday.Domain;
using Mayday.Domain.Components;
using Mayday.Domain.MotionPlanning;
using Mayday.Domain.MotionPlanning.Internal.Gait;
using RobotDomain.Geometry;
using TestSupport;
using UnitsNet;
using Xunit;
using static LanguageExt.Prelude;
using static Mayday.Domain.MotionPlanning.MaydayPlannerStatus;
using Length = UnitsNet.Length;

namespace MaydayTests.Unit.Domain.MotionPlanning.Internal.Gait;

[TestSubject(typeof(WalkingCore))]
public class WalkingCoreTests
{
    static readonly WalkingParameters Parameters = WalkingParameters.Default;
    static readonly TimeSpan Dt = WalkingCore.SampleInterval;
    static readonly Transform StandingLean = Motion.StandingStill.Lean;

    // Every leg reaches a box in its own frame that holds its footprint with room to step (comment on GaitReach).
    static readonly GaitReach Reach = new();
    static readonly LegRegions Regions = LegRegions.Build(Reach);

    // Fast enough that no swing in these tests needs lengthening.
    static readonly RotationalSpeed FastJoints = RotationalSpeed.FromRevolutionsPerSecond(10);

    static readonly Dictionary<MaydayLegId, Xyz> Footprints = MaydayLegId.AllLegIds.ToDictionary(
        l => l, l => Stance.GetFootprintInGroundFrameFor(l, Stance.DefaultStanceRadius));

    static Twist Forward(double centimetersPerSecond) =>
        new(new XyzSpeed(Speed.FromCentimetersPerSecond(centimetersPerSecond), Speed.Zero, Speed.Zero), RpySpeed.Zero);

    static Twist Turning(double revolutionsPerSecond) =>
        new(XyzSpeed.Zero, new RpySpeed(RotationalSpeed.Zero, RotationalSpeed.Zero, RotationalSpeed.FromRevolutionsPerSecond(revolutionsPerSecond)));

    static Option<WalkingGoal> GoalOf(Twist twist, Transform? lean = null, TimeSpan? leanArrivesIn = null) =>
        Some(new WalkingGoal(twist, lean ?? StandingLean, leanArrivesIn ?? TimeSpan.FromSeconds(2), Stance.DefaultStanceRadius));

    static Xyz InLegFrame(MaydayLegId legId, Xyz groundPoint, Transform lean) =>
        (Transform.FromXyz(groundPoint) - lean).Xyz.ViewedFrom(legId);

    // Every foot grounded at its footprint, moved by the given offsets in metres, with the posture the reach gives
    // there, as the planner seeds it.
    static WalkingState StandingAt(params (MaydayLegId LegId, double X, double Y)[] offsets)
    {
        var positions = MaydayLegId.AllLegIds.ToDictionary(
            l => l,
            l => offsets.Where(o => o.LegId == l).Aggregate(Footprints[l], (p, o) => p + new Xyz(o.X, o.Y, 0)));
        var postures = MaydayLegId.AllLegIds.ToDictionary(
            l => l, l => Reach.PostureFor(l, InLegFrame(l, positions[l], StandingLean), MaydayLegPosture.Standing));

        return WalkingState.AllGrounded(
            MaydayStructureSet<Xyz>.FromLegDict(positions),
            MaydayStructureSet<MaydayLegPosture>.FromLegDict(postures),
            StandingLean);
    }

    static WalkingTickResult Next(
        WalkingState state, Option<WalkingGoal> goal, RotationalSpeed? jointSpeedLimit = null) =>
        WalkingCore.Next(state, goal, Dt, Parameters, Regions, Reach, jointSpeedLimit ?? FastJoints);

    // The results of ticking from the state for the given time.
    static List<WalkingTickResult> TickFor(WalkingState state, Option<WalkingGoal> goal, TimeSpan duration)
    {
        var results = new List<WalkingTickResult>();
        for (var t = TimeSpan.Zero; t < duration; t += Dt)
        {
            var result = Next(state, goal);
            results.Add(result);
            state = result.State;
        }

        return results;
    }

    static IEnumerable<MaydayLegId> SwingingLegs(WalkingState state) =>
        MaydayLegId.AllLegIds.Where(l => state.Legs[l] is SwingingLeg);

    static double HorizontalDistance(Xyz a, Xyz b) => Math.Sqrt(Math.Pow((a - b).X.Meters, 2) + Math.Pow((a - b).Y.Meters, 2));

    [Fact]
    public void GivenStandingAtTheFootprintsWithoutAGoal_WhenNext_ThenIsIdleAndSendsTheTipsWhereTheyStand()
    {
        // Given
        var state = StandingAt();

        // When
        var result = Next(state, None);

        // Then
        Assert.True(result.Status.IsIdle);
        Assert.All(MaydayLegId.AllLegIds, l =>
        {
            var expected = Stance.GetTipPositionInThoraxFrameFor(l, Motion.StandingStill);
            Assert.True((result.ThoraxFrameTargets[l] - expected).Length.Meters < 1e-9, $"{l} target");
            Assert.Equal(new GroundedLeg(Footprints[l], state.Legs[l].LastCommandedPosture), result.State.Legs[l]);
            Assert.Equal(new LegStatus(Phase.Grounded, Footprints[l], LegRegions.TravelLimit, 0, Block.None, false), result.Status.Legs[l]);
        });
        Assert.Equal(6, result.Status.PostureLookups);
    }

    public record DriftCapInput(TestId Id, Twist Goal, bool ClampedExpected)
    {
        public override string ToString() => Id;
    }

    public static TheoryData<DriftCapInput> DataFor_GivenGoal_WhenRampedUp_ThenNoFootprintDriftsFasterThanTheCap() =>
    [
        new("slow forward is kept", Forward(0.5), ClampedExpected: false),
        new("fast forward is scaled down", Forward(5), ClampedExpected: true),
        new("fast turn is scaled down", Turning(0.05), ClampedExpected: true),
    ];

    [Theory]
    [MemberData(nameof(DataFor_GivenGoal_WhenRampedUp_ThenNoFootprintDriftsFasterThanTheCap))]
    public void GivenGoal_WhenRampedUp_ThenNoFootprintDriftsFasterThanTheCap(DriftCapInput input)
    {
        // Given
        var state = StandingAt();

        // When
        var last = TickFor(state, GoalOf(input.Goal), TimeSpan.FromSeconds(2)).Last();

        // Then
        double Fastest(Twist twist) => Footprints.Values.Max(f => GroundMotion.DriftSpeed(f, twist).MetersPerSecond);
        Assert.Equal(input.ClampedExpected, last.Status.TwistClamped);
        Assert.Equal(
            input.ClampedExpected ? WalkingCore.FootDriftCap.MetersPerSecond : Fastest(input.Goal),
            Fastest(last.Status.AchievedTwist),
            1e-9);
    }

    public record UrgencyInput(
        TestId Id, (MaydayLegId LegId, double X, double Y)[] Offsets, MaydayLegId LiftedExpected, MaydayLegId BlockedExpected)
    {
        public override string ToString() => Id;
    }

    public static TheoryData<UrgencyInput> DataFor_GivenTwoFeetAwayFromHome_WhenNext_ThenTheMoreUrgentLiftsAndTheOtherWaits() =>
    [
        new("the farther first",
            [(MaydayLegId.LeftFront, 0.015, 0), (MaydayLegId.LeftBack, 0.025, 0)],
            LiftedExpected: MaydayLegId.LeftBack, BlockedExpected: MaydayLegId.LeftFront),
        new("on a tie, the first in ring order from the front-left",
            [(MaydayLegId.RightBack, 0.02, 0), (MaydayLegId.LeftFront, 0.02, 0)],
            LiftedExpected: MaydayLegId.LeftFront, BlockedExpected: MaydayLegId.RightBack),
    ];

    [Theory]
    [MemberData(nameof(DataFor_GivenTwoFeetAwayFromHome_WhenNext_ThenTheMoreUrgentLiftsAndTheOtherWaits))]
    public void GivenTwoFeetAwayFromHome_WhenNext_ThenTheMoreUrgentLiftsAndTheOtherWaits(UrgencyInput input)
    {
        // Given
        var state = StandingAt(input.Offsets);

        // When
        var result = Next(state, GoalOf(Twist.Zero));

        // Then
        var lifted = Assert.IsType<SwingingLeg>(result.State.Legs[input.LiftedExpected]);
        Assert.Equal(Footprints[input.LiftedExpected], lifted.Swing.Landing);
        Assert.IsType<GroundedLeg>(result.State.Legs[input.BlockedExpected]);
        Assert.Equal(Block.LegsInAir, result.Status.Legs[input.BlockedExpected].BlockedBy);
        Assert.Equal(Phase.Swinging, result.Status.Legs[input.LiftedExpected].Phase);
    }

    [Fact]
    public void GivenEveryFootAwayFromHome_WhenTickingAtZeroTwist_ThenTheyStepHomeOneAtATimeAndStand()
    {
        // Given
        var state = StandingAt(
            (MaydayLegId.LeftFront, 0.015, 0), (MaydayLegId.LeftCenter, 0, -0.02), (MaydayLegId.LeftBack, -0.015, 0.01),
            (MaydayLegId.RightBack, 0.02, 0), (MaydayLegId.RightCenter, -0.01, 0.01), (MaydayLegId.RightFront, 0, 0.015));

        // When
        var results = TickFor(state, GoalOf(Twist.Zero), TimeSpan.FromSeconds(10));

        // Then
        Assert.All(results, r => Assert.True(SwingingLegs(r.State).Count() <= WalkingCore.MaxLegsInAir));
        var last = results.Last();
        Assert.All(MaydayLegId.AllLegIds, l =>
        {
            var grounded = Assert.IsType<GroundedLeg>(last.State.Legs[l]);
            Assert.True(HorizontalDistance(grounded.Position, Footprints[l]) < 1e-9, $"{l} is home");
        });
        Assert.False(last.Status.IsIdle);
    }

    [Fact]
    public void GivenALegInTheAirAndAnotherAwayFromHome_WhenTheGoalIsCleared_ThenTheSwingLandsNoLegLiftsAndThePlannerTurnsIdle()
    {
        // Given
        var lifted = Next(StandingAt((MaydayLegId.LeftFront, 0.02, 0)), GoalOf(Twist.Zero)).State;
        var state = lifted.WithLeg(MaydayLegId.RightBack, new GroundedLeg(
            Footprints[MaydayLegId.RightBack] + new Xyz(0.03, 0, 0), lifted.Legs.RB.LastCommandedPosture));
        var swing = Assert.IsType<SwingingLeg>(state.Legs.LF).Swing;

        // When
        var results = TickFor(state, None, swing.Duration + Dt);

        // Then
        var landed = results.FindIndex(r => r.State.Legs.LF is GroundedLeg);
        Assert.True(landed >= 0, "the swing lands");
        Assert.All(results.Take(landed), r => Assert.False(r.Status.IsIdle));
        Assert.True(results.Last().Status.IsIdle);
        Assert.Equal(new GroundedLeg(swing.Landing, results[landed].State.Legs.LF.LastCommandedPosture), results.Last().State.Legs.LF);
        Assert.All(results, r => Assert.IsType<GroundedLeg>(r.State.Legs.RB));
    }

    [Fact]
    public void GivenAFootOutsideItsHardRegion_WhenNext_ThenItCannotLiftAndIsFlagged()
    {
        // Given: the left centre leg faces +y; its foot stands 14 cm farther out, beyond the reach's box.
        var state = StandingAt((MaydayLegId.LeftCenter, 0, 0.14));

        // When
        var result = Next(state, GoalOf(Twist.Zero));

        // Then
        Assert.IsType<GroundedLeg>(result.State.Legs.LC);
        Assert.Equal(Block.SwingReach, result.Status.Legs.LC.BlockedBy);
        Assert.Equal(
            MaydayLegId.AllLegIds.ToDictionary(l => l, l => l == MaydayLegId.LeftCenter),
            MaydayLegId.AllLegIds.ToDictionary(l => l, l => result.Status.Legs[l].OutsideHardRegion));
    }

    public record JointSpeedInput(TestId Id, double LimitRevolutionsPerSecond, string SwingExpected)
    {
        public override string ToString() => Id;
    }

    // A 3 cm step home at zero twist has a nominal swing of 0.3 s, whose 3 cm lift turns the fake tibia up to about
    // 0.02 rev per 50 ms sample; over 0.8 s, under 0.008 rev.
    public static TheoryData<JointSpeedInput> DataFor_GivenJointSpeedLimit_WhenAFootLifts_ThenItsSwingIsLengthenedAsNeeded() =>
    [
        new("fast joints: the nominal swing", LimitRevolutionsPerSecond: 10, SwingExpected: "nominal"),
        new("slower joints: a longer swing", 0.25, "lengthened"),
        new("too slow for the longest swing: no lift", 0.05, "none"),
    ];

    [Theory]
    [MemberData(nameof(DataFor_GivenJointSpeedLimit_WhenAFootLifts_ThenItsSwingIsLengthenedAsNeeded))]
    public void GivenJointSpeedLimit_WhenAFootLifts_ThenItsSwingIsLengthenedAsNeeded(JointSpeedInput input)
    {
        // Given
        var state = StandingAt((MaydayLegId.LeftFront, 0.03, 0));
        var limit = RotationalSpeed.FromRevolutionsPerSecond(input.LimitRevolutionsPerSecond);
        var nominal = SwingPath.NominalDuration(Length.FromCentimeters(3), Speed.Zero, Parameters);

        // When
        var result = Next(state, GoalOf(Twist.Zero), limit);

        // Then
        var swing = (result.State.Legs.LF as SwingingLeg)?.Swing;
        var actual = swing switch
        {
            null => "none",
            _ when swing.Duration == nominal => "nominal",
            _ when swing.Duration > nominal && swing.Duration <= Parameters.MaxSwingDuration => "lengthened",
            _ => $"unexpected {swing.Duration}",
        };
        Assert.Equal(input.SwingExpected, actual);
        Assert.Equal(swing is null ? Block.SwingJointSpeed : Block.None, result.Status.Legs.LF.BlockedBy);
    }

    [Fact]
    public void GivenASwingAimedAwayFromItsLandingPoint_WhenNext_ThenItIsReAimedThere()
    {
        // Given: the left front foot lifted to step 2 cm past its footprint, though at zero twist it lands on it.
        var lift = Footprints[MaydayLegId.LeftFront] - new Xyz(0.02, 0, 0);
        var swing = SwingPath.Between(lift, Footprints[MaydayLegId.LeftFront] + new Xyz(0.02, 0, 0), TimeSpan.FromSeconds(0.5), Parameters);
        var standing = StandingAt();
        var state = standing.WithLeg(MaydayLegId.LeftFront, new SwingingLeg(swing, Dt, standing.Legs.LF.LastCommandedPosture));

        // When
        var result = Next(state, GoalOf(Twist.Zero));

        // Then
        var reAimed = Assert.IsType<SwingingLeg>(result.State.Legs.LF);
        Assert.Equal(Footprints[MaydayLegId.LeftFront], reAimed.Swing.Landing);
        Assert.Equal(swing.Duration, reAimed.Swing.Duration);
    }

    public record LeanInput(TestId Id, double ShiftCentimeters, double ArrivesInSeconds, double ShiftExpectedCentimeters)
    {
        public override string ToString() => Id;
    }

    // A shift of 2 cm/s, the lean shift rate, moves 0.1 cm in a 50 ms tick.
    public static TheoryData<LeanInput> DataFor_GivenEveryFootHomeAndTheBodyAtRest_WhenTheGoalLeans_ThenTheLeanMovesTowardItWithinTheRate() =>
    [
        new("on the path to arrive in time", ShiftCentimeters: 2, ArrivesInSeconds: 2, ShiftExpectedCentimeters: 0.05),
        new("limited by the shift rate", 2, 0.5, 0.1),
        new("arrives this tick", 0.05, 0.01, 0.05),
    ];

    [Theory]
    [MemberData(nameof(DataFor_GivenEveryFootHomeAndTheBodyAtRest_WhenTheGoalLeans_ThenTheLeanMovesTowardItWithinTheRate))]
    public void GivenEveryFootHomeAndTheBodyAtRest_WhenTheGoalLeans_ThenTheLeanMovesTowardItWithinTheRate(LeanInput input)
    {
        // Given
        var state = StandingAt();
        var goalLean = StandingLean with { Xyz = StandingLean.Xyz + new Xyz(input.ShiftCentimeters / 100, 0, 0) };

        // When
        var result = Next(state, GoalOf(Twist.Zero, goalLean, TimeSpan.FromSeconds(input.ArrivesInSeconds)));

        // Then
        var shift = result.Status.AppliedLean.Xyz - StandingLean.Xyz;
        Assert.Equal(new Xyz(input.ShiftExpectedCentimeters / 100, 0, 0), shift, new XyzComparer(1e-9));
        Assert.Equal(result.Status.AppliedLean, result.State.AppliedLean);
        Assert.True(
            (result.ThoraxFrameTargets.LF - (Transform.FromXyz(Footprints[MaydayLegId.LeftFront]) - result.Status.AppliedLean).Xyz).Length.Meters < 1e-9,
            "the tips are placed under the applied lean");
    }

    [Fact]
    public void GivenAFootAwayFromHome_WhenTheGoalLeans_ThenTheLeanIsHeld()
    {
        // Given
        var state = StandingAt((MaydayLegId.LeftFront, 0.015, 0));
        var goalLean = StandingLean with { Xyz = StandingLean.Xyz + new Xyz(0.02, 0, 0) };

        // When
        var result = Next(state, GoalOf(Twist.Zero, goalLean));

        // Then
        Assert.Equal(StandingLean, result.Status.AppliedLean);
    }

    [Fact]
    public void GivenStanding_WhenNext_ThenEachLegKeepsThePostureTheReachGivesItsTarget()
    {
        // Given
        var state = StandingAt((MaydayLegId.LeftFront, 0.015, 0));

        // When
        var result = Next(state, None);

        // Then
        Assert.All(MaydayLegId.AllLegIds, l => Assert.Equal(
            Reach.PostureFor(l, result.ThoraxFrameTargets[l].ViewedFrom(l), state.Legs[l].LastCommandedPosture),
            result.State.Legs[l].LastCommandedPosture));
    }

    sealed class XyzComparer(double tolerance) : IEqualityComparer<Xyz>
    {
        public bool Equals(Xyz? a, Xyz? b) => a is not null && b is not null && (a - b).Length.Meters <= tolerance;

        public int GetHashCode(Xyz obj) => 0;
    }

    // Every leg reaches a box in its own frame, from 6 cm to 28 cm out, 12 cm to either side and from 15 cm below
    // the mount up to it; the footprints stand about 16 cm out and 8 cm below. Its postures turn the coxa and tibia
    // one revolution per metre the tip moves sideways and up, so a swing turns them in proportion to its speed.
    sealed class GaitReach : LegReach
    {
        public bool Covers(MaydayLegId legId, Xyz legFrameTip) =>
            legFrameTip.X.Meters is >= 0.06 and <= 0.28
            && Math.Abs(legFrameTip.Y.Meters) <= 0.12
            && legFrameTip.Z.Meters is >= -0.15 and <= 0.0;

        public MaydayLegPosture PostureFor(MaydayLegId legId, Xyz legFrameTip, MaydayLegPosture startingPosture) =>
            MaydayLegPosture.FromRevolutions(legFrameTip.Y.Meters, 0, legFrameTip.Z.Meters);
    }
}
