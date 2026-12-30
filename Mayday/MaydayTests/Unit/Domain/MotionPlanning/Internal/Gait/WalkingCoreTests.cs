using JetBrains.Annotations;
using LanguageExt;
using Mayday.Domain;
using Mayday.Domain.Components;
using Mayday.Domain.MotionPlanning;
using Mayday.Domain.MotionPlanning.Internal.Gait;
using MaydayTests.Unit.Domain.MotionPlanning.Internal.Gait.Base;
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
    static readonly WalkingParameters Parameters = GaitReach.Parameters;
    static readonly TimeSpan Dt = WalkingCore.SampleInterval;
    static readonly Transform StandingLean = GaitReach.StandingLean;

    // Every leg reaches a box in its own frame that holds its footprint with room to step (comment on GaitReach).
    static readonly GaitReach Reach = new();
    static readonly LegRegions Regions = GaitReach.Regions;

    // Fast enough that no swing in these tests needs lengthening.
    static readonly RotationalSpeed FastJoints = RotationalSpeed.FromRevolutionsPerSecond(10);

    static readonly Dictionary<MaydayLegId, Xyz> Footprints = MaydayLegId.AllLegIds.ToDictionary(
        l => l, l => Stance.GetFootprintInGroundFrameFor(l, GaitReach.StanceWidth));

    static Twist Forward(double centimetersPerSecond) =>
        new(new XyzSpeed(Speed.FromCentimetersPerSecond(centimetersPerSecond), Speed.Zero, Speed.Zero), RpySpeed.Zero);

    static Twist Turning(double revolutionsPerSecond) =>
        new(XyzSpeed.Zero, new RpySpeed(RotationalSpeed.Zero, RotationalSpeed.Zero, RotationalSpeed.FromRevolutionsPerSecond(revolutionsPerSecond)));

    static Twist TwistOf(double xCmPerS, double yCmPerS, double yawRevPerS) =>
        new(
            new XyzSpeed(Speed.FromCentimetersPerSecond(xCmPerS), Speed.FromCentimetersPerSecond(yCmPerS), Speed.Zero),
            new RpySpeed(RotationalSpeed.Zero, RotationalSpeed.Zero, RotationalSpeed.FromRevolutionsPerSecond(yawRevPerS)));

    // Around the body from the front-left; each leg's neighbours are beside it, the first and last included.
    static readonly MaydayLegId[] Ring =
    [
        MaydayLegId.LeftFront, MaydayLegId.LeftCenter, MaydayLegId.LeftBack,
        MaydayLegId.RightBack, MaydayLegId.RightCenter, MaydayLegId.RightFront,
    ];

    static void AssertTwistEqual(Twist expected, Twist actual)
    {
        Assert.Equal(expected.Xyz.X.MetersPerSecond, actual.Xyz.X.MetersPerSecond, 1e-9);
        Assert.Equal(expected.Xyz.Y.MetersPerSecond, actual.Xyz.Y.MetersPerSecond, 1e-9);
        Assert.Equal(expected.Rpy.Y.RadiansPerSecond, actual.Rpy.Y.RadiansPerSecond, 1e-9);
    }

    static Option<WalkingGoal> GoalOf(
        Twist twist, Transform? lean = null, TimeSpan? leanArrivesIn = null, Length? stanceWidth = null) =>
        Some(new WalkingGoal(
            twist, lean ?? StandingLean, leanArrivesIn ?? TimeSpan.FromSeconds(2), stanceWidth ?? GaitReach.StanceWidth));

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
            var expected = Stance.GetTipPositionInThoraxFrameFor(l, new Motion(Twist.Zero, StandingLean, GaitReach.StanceWidth));
            Assert.True((result.ThoraxFrameTargets[l] - expected).Length.Meters < 1e-9, $"{l} target");
            Assert.Equal(new GroundedLeg(Footprints[l], state.Legs[l].LastCommandedPosture), result.State.Legs[l]);
            Assert.Equal(new LegStatus(Phase.Grounded, Footprints[l], LegRegions.TravelLimit, 0, Block.None, false), result.Status.Legs[l]);
        });
        Assert.Equal(6, result.Status.PostureLookups);
    }

    public record CapInput(TestId Id, Twist Goal, Twist TargetExpected, bool ClampedExpected)
    {
        public override string ToString() => Id;
    }

    // Default caps: 0.08 m/s and 0.05 rev/s.
    public static TheoryData<CapInput> DataFor_GivenGoal_WhenRampedUp_ThenTheTwistIsCappedKeepingItsDirectionAndCurvature() =>
    [
        new("within the caps: kept", Forward(1.5), Forward(1.5), ClampedExpected: false),
        new("walking too fast: scaled to the speed cap", Forward(12), Forward(8), ClampedExpected: true),
        new("sideways too: the speed over both axes", TwistOf(9, 12, 0), TwistOf(4.8, 6.4, 0), ClampedExpected: true),
        new("turning too fast: scaled to the turn cap", Turning(0.08), Turning(0.05), ClampedExpected: true),
        new("walking and turning: the stricter cap scales both", TwistOf(2, 0, 0.1), TwistOf(1, 0, 0.05), ClampedExpected: true),
    ];

    [Theory]
    [MemberData(nameof(DataFor_GivenGoal_WhenRampedUp_ThenTheTwistIsCappedKeepingItsDirectionAndCurvature))]
    public void GivenGoal_WhenRampedUp_ThenTheTwistIsCappedKeepingItsDirectionAndCurvature(CapInput input)
    {
        // Given: standing, with room for every foot to drift at the caps.
        var state = StandingAt();

        // When: the first tick after seeding ramps toward no twist while it works out the body-speed factor.
        var results = TickFor(state, GoalOf(input.Goal), 2 * Dt);

        // Then
        Assert.Equal(Twist.Zero, results[0].State.Ramp.Target);
        Assert.Equal(1, results[0].Status.BodySpeedFactor);
        Assert.Equal(input.ClampedExpected, results[1].Status.TwistClamped);
        AssertTwistEqual(input.TargetExpected, results[1].State.Ramp.Target);
    }

    public record WidthInput(TestId Id, Length Goal, Length AppliedExpected, bool ClampedExpected)
    {
        public override string ToString() => Id;
    }

    // GaitReach's range: 0.8 to 1.15 times its width.
    public static TheoryData<WidthInput> DataFor_GivenGoalWidth_WhenTickingAtZeroTwist_ThenTheWidthIsClampedToTheRangeAndTheFeetStepToItsFootprints() =>
    [
        new(
            "inside the range: kept",
            GaitReach.StanceWidth * 0.9,
            GaitReach.StanceWidth * 0.9,
            ClampedExpected: false),
        new(
            "below the range: the least width",
            GaitReach.StanceWidth * 0.5,
            Parameters.StanceWidthRange.Min,
            ClampedExpected: true),
        new(
            "above the range: the greatest width",
            GaitReach.StanceWidth * 2,
            Parameters.StanceWidthRange.Max,
            ClampedExpected: true),
    ];

    [Theory]
    [MemberData(nameof(DataFor_GivenGoalWidth_WhenTickingAtZeroTwist_ThenTheWidthIsClampedToTheRangeAndTheFeetStepToItsFootprints))]
    public void GivenGoalWidth_WhenTickingAtZeroTwist_ThenTheWidthIsClampedToTheRangeAndTheFeetStepToItsFootprints(
        WidthInput input)
    {
        // Given
        var state = StandingAt();

        // When
        var results = TickFor(state, GoalOf(Twist.Zero, stanceWidth: input.Goal), TimeSpan.FromSeconds(10));

        // Then
        Assert.All(results, r => Assert.Equal(Some(input.AppliedExpected), r.Status.AppliedStanceWidth));
        Assert.All(results, r => Assert.Equal(input.ClampedExpected, r.Status.WidthClamped));
        Assert.All(MaydayLegId.AllLegIds, l =>
        {
            var grounded = Assert.IsType<GroundedLeg>(results.Last().State.Legs[l]);
            var footprint = Stance.GetFootprintInGroundFrameFor(l, input.AppliedExpected);
            Assert.True(HorizontalDistance(grounded.Position, footprint) < 1e-9, $"{l} is at its new footprint");
        });
    }

    [Fact]
    public void GivenStandingWithoutAGoal_WhenNext_ThenNoWidthIsApplied()
    {
        // Given
        var state = StandingAt();

        // When
        var result = Next(state, None);

        // Then
        Assert.Equal(Option<Length>.None, result.Status.AppliedStanceWidth);
        Assert.False(result.Status.WidthClamped);
    }

    [Fact]
    public void GivenAFootThatCannotLiftNearItsHardRegionsEdge_WhenWalking_ThenTheBodySlowsByItsRoomAndNamesIt()
    {
        // Given: the left front foot moved back along its drift until it has under 2 cm to the edge of its hard region,
        // where it wants to lift but cannot while its neighbour, the left centre leg, swings.
        var twist = Forward(2);
        var lean = StandingLean;
        var offset = Enumerable.Range(0, 200)
            .Select(mm => -mm / 1000.0)
            .First(x => Regions.HardTravel(
                MaydayLegId.LeftFront, Footprints[MaydayLegId.LeftFront] + new Xyz(x, 0, 0), twist, lean).Centimeters < 2);
        var standing = StandingAt((MaydayLegId.LeftFront, offset, 0));
        var swing = SwingPath.Between(
            Footprints[MaydayLegId.LeftCenter], Footprints[MaydayLegId.LeftCenter], TimeSpan.FromSeconds(0.8), Parameters);
        var state = standing.WithLeg(
            MaydayLegId.LeftCenter, new SwingingLeg(swing, TimeSpan.Zero, standing.Legs.LC.LastCommandedPosture));

        // When
        var results = TickFor(state, GoalOf(twist), 2 * Dt);

        // Then
        var first = results[0].Status;
        Assert.Equal(Block.Neighbour, first.Legs.LF.BlockedBy);
        Assert.InRange(first.BodySpeedFactor, 0.01, 0.99);
        Assert.Equal(Some(MaydayLegId.LeftFront), first.LimitingLeg);
        AssertTwistEqual(Forward(2 * first.BodySpeedFactor), results[1].State.Ramp.Target);
    }

    public record UrgencyInput(
        TestId Id, (MaydayLegId LegId, double X, double Y)[] Offsets, MaydayLegId LiftedExpected, MaydayLegId BlockedExpected)
    {
        public override string ToString() => Id;
    }

    public static TheoryData<UrgencyInput> DataFor_GivenTwoNeighboursAwayFromHome_WhenNext_ThenTheMoreUrgentLiftsAndTheOtherWaits() =>
    [
        new("the farther first",
            [(MaydayLegId.LeftFront, 0.015, 0), (MaydayLegId.LeftCenter, 0.025, 0)],
            LiftedExpected: MaydayLegId.LeftCenter, BlockedExpected: MaydayLegId.LeftFront),
        new("on a tie, the first in ring order from the front-left",
            [(MaydayLegId.RightFront, 0.02, 0), (MaydayLegId.LeftFront, 0.02, 0)],
            LiftedExpected: MaydayLegId.LeftFront, BlockedExpected: MaydayLegId.RightFront),
    ];

    [Theory]
    [MemberData(nameof(DataFor_GivenTwoNeighboursAwayFromHome_WhenNext_ThenTheMoreUrgentLiftsAndTheOtherWaits))]
    public void GivenTwoNeighboursAwayFromHome_WhenNext_ThenTheMoreUrgentLiftsAndTheOtherWaits(UrgencyInput input)
    {
        // Given
        var state = StandingAt(input.Offsets);

        // When
        var result = Next(state, GoalOf(Twist.Zero));

        // Then
        var lifted = Assert.IsType<SwingingLeg>(result.State.Legs[input.LiftedExpected]);
        Assert.Equal(Footprints[input.LiftedExpected], lifted.Swing.Landing);
        Assert.IsType<GroundedLeg>(result.State.Legs[input.BlockedExpected]);
        Assert.Equal(Block.Neighbour, result.Status.Legs[input.BlockedExpected].BlockedBy);
        Assert.Equal(Phase.Swinging, result.Status.Legs[input.LiftedExpected].Phase);
    }

    [Fact]
    public void GivenThreeFeetAwayFromHomeNoTwoNeighbours_WhenNext_ThenTheTwoMostUrgentLiftAndTheThirdWaits()
    {
        // Given
        var state = StandingAt(
            (MaydayLegId.LeftFront, 0.025, 0), (MaydayLegId.LeftBack, 0.02, 0), (MaydayLegId.RightCenter, 0.015, 0));

        // When
        var result = Next(state, GoalOf(Twist.Zero));

        // Then
        Assert.Equal([MaydayLegId.LeftFront, MaydayLegId.LeftBack], SwingingLegs(result.State));
        Assert.Equal(Block.LegsInAir, result.Status.Legs.RC.BlockedBy);
    }

    public record StabilityInput(TestId Id, MaydayLegId Away, bool LiftsExpected)
    {
        public override string ToString() => Id;
    }

    // With a 15 cm margin: without a front foot the centre of mass is about 10 cm from the nearest edge, without a
    // centre foot about 18 cm.
    public static TheoryData<StabilityInput> DataFor_GivenAFootAwayFromHome_WhenNext_ThenItLiftsOnlyIfTheOthersHoldTheRobotWithTheMargin() =>
    [
        new("a front foot: refused", MaydayLegId.LeftFront, LiftsExpected: false),
        new("a centre foot: lifts", MaydayLegId.LeftCenter, LiftsExpected: true),
    ];

    [Theory]
    [MemberData(nameof(DataFor_GivenAFootAwayFromHome_WhenNext_ThenItLiftsOnlyIfTheOthersHoldTheRobotWithTheMargin))]
    public void GivenAFootAwayFromHome_WhenNext_ThenItLiftsOnlyIfTheOthersHoldTheRobotWithTheMargin(StabilityInput input)
    {
        // Given
        var state = StandingAt((input.Away, 0.02, 0));
        var parameters = GaitReach.WithStabilityMargin(Length.FromCentimeters(15));

        // When
        var result = WalkingCore.Next(state, GoalOf(Twist.Zero), Dt, parameters, Regions, Reach, FastJoints);

        // Then
        Assert.Equal(input.LiftsExpected, result.State.Legs[input.Away] is SwingingLeg);
        Assert.Equal(input.LiftsExpected ? Block.None : Block.Stability, result.Status.Legs[input.Away].BlockedBy);
    }

    [Fact]
    public void GivenEveryFootAwayFromHome_WhenTickingAtZeroTwist_ThenTheyStepHomeAFewAtATimeNeverNeighboursAndStand()
    {
        // Given
        var state = StandingAt(
            (MaydayLegId.LeftFront, 0.015, 0), (MaydayLegId.LeftCenter, 0, -0.02), (MaydayLegId.LeftBack, -0.015, 0.01),
            (MaydayLegId.RightBack, 0.02, 0), (MaydayLegId.RightCenter, -0.01, 0.01), (MaydayLegId.RightFront, 0, 0.015));

        // When
        var results = TickFor(state, GoalOf(Twist.Zero), TimeSpan.FromSeconds(10));

        // Then
        Assert.All(results, r => Assert.True(SwingingLegs(r.State).Count() <= Parameters.MaxLegsInAir));
        Assert.All(results, r => Assert.DoesNotContain(
            Ring.Zip(Ring.Skip(1).Append(Ring[0])),
            n => r.State.Legs[n.First] is SwingingLeg && r.State.Legs[n.Second] is SwingingLeg));
        Assert.Contains(results, r => SwingingLegs(r.State).Count() == 2);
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
    public void GivenAFootOutsideItsHardRegion_WhenTickingAtZeroTwist_ThenItIsFlaggedUntilItStepsInAndNeverLeavesAgain()
    {
        // Given: the left centre leg faces +y; its foot stands 0.14 m farther out, beyond the reach's box.
        var state = StandingAt((MaydayLegId.LeftCenter, 0, 0.14));

        // When
        var results = TickFor(state, GoalOf(Twist.Zero), TimeSpan.FromSeconds(2));

        // Then
        Assert.IsType<SwingingLeg>(results[0].State.Legs.LC);
        Assert.Equal(
            MaydayLegId.AllLegIds.ToDictionary(l => l, l => l == MaydayLegId.LeftCenter),
            MaydayLegId.AllLegIds.ToDictionary(l => l, l => results[0].Status.Legs[l].OutsideHardRegion));
        var isInside = results.Select(r => !r.Status.Legs.LC.OutsideHardRegion).ToList();
        Assert.All(isInside.SkipWhile(inside => !inside), Assert.True);
        var landed = Assert.IsType<GroundedLeg>(results.Last().State.Legs.LC);
        Assert.True(HorizontalDistance(landed.Position, Footprints[MaydayLegId.LeftCenter]) < 1e-9, "it is home");
        Assert.True(isInside.Last());
    }

    [Fact]
    public void GivenAFootAndItsLandingPointOutsideItsHardRegion_WhenNext_ThenItCannotLift()
    {
        // Given: the body 0.17 m up, so every footprint lies below the reach's box, and one foot away from home.
        var state = StandingAt((MaydayLegId.LeftCenter, 0, 0.03)) with
        {
            AppliedLean = Transform.FromXyz(new Xyz(0, 0, 0.17)),
        };

        // When
        var result = Next(state, GoalOf(Twist.Zero));

        // Then
        Assert.IsType<GroundedLeg>(result.State.Legs.LC);
        Assert.Equal(Block.SwingReach, result.Status.Legs.LC.BlockedBy);
    }

    [Fact]
    public void GivenAFootJustOutsideItsHardRegionWithinTheSettleToleranceOfHome_WhenNext_ThenItStepsIn()
    {
        // Given: the body leaned back until the left front foot, 0.008 m off its footprint, is out of reach and its
        // footprint is not.
        var leg = MaydayLegId.LeftFront;
        var state = StandingAt((leg, 0.008, 0));
        var lean = Enumerable.Range(0, 200)
            .Select(i => Transform.FromXyz(new Xyz(-0.001 * i, 0, 0.08)))
            .First(l => !Regions.InHard(leg, InLegFrame(leg, ((GroundedLeg)state.Legs[leg]).Position, l)));
        Assert.True(Regions.InHard(leg, InLegFrame(leg, Footprints[leg], lean)), "The footprint is out of reach too.");
        var goal = GoalOf(Twist.Zero, lean);

        // When
        // The body leans this far over the feet that only the reach is at stake, not the robot's balance.
        var result = WalkingCore.Next(
            state with { AppliedLean = lean }, goal, Dt,
            GaitReach.WithStabilityMargin(Length.FromNanometers(1)), Regions, Reach, FastJoints);

        // Then
        Assert.IsType<SwingingLeg>(result.State.Legs[leg]);
    }

    [Fact]
    public void GivenLittleRoomBehindAFootprint_WhenTheFootSteps_ThenItLandsMoreThanHalfAStepAheadOfIt()
    {
        // Given: walking to the left with the body leaned that way, toward the left centre foot, so that the ground
        // carries that foot out of its region soon after its footprint; the foot stands past its footprint.
        var leg = MaydayLegId.LeftCenter;
        var twist = new Twist(XyzSpeed.Zero with { Y = Speed.FromMetersPerSecond(0.05) }, RpySpeed.Zero);
        var lean = StandingLean with { Xyz = new Xyz(0, 0.06, StandingLean.Xyz.Z.Meters) };
        var state = StandingAt((leg, 0, -0.02)) with
        {
            AppliedLean = lean,
            BodySpeedFactor = 1,
            Ramp = TwistRamp.AtRest.Next(twist, TimeSpan.FromSeconds(5), Parameters),
        };
        var past = Regions.RemainingTravel(leg, Footprints[leg], twist, lean, Parameters);
        var step = StepLength.For(
            Speed.FromMetersPerSecond(0.05), Regions.MaxStep(leg, Footprints[leg], twist, lean, Parameters), Parameters);

        // When
        // Only the landing point is at stake, not the robot's balance.
        var result = WalkingCore.Next(
            state, GoalOf(twist, lean), Dt, GaitReach.WithStabilityMargin(Length.FromNanometers(1)), Regions, Reach, FastJoints);

        // Then
        var ahead = Assert.IsType<SwingingLeg>(result.State.Legs[leg]).Swing.Landing.Y - Footprints[leg].Y;
        Assert.True(past < step / 2, $"{past} of room is enough for half of {step}.");
        Assert.Equal((step - past).Meters, ahead.Meters, 1e-6);
    }

    public record ClearanceInput(TestId Id, double CentreX, double CentreY, double? LandingXExpected)
    {
        public override string ToString() => Id;
    }

    // The left front foot, walking backward, lands up to 0.025 m behind its footprint at x = 0.195 m; the left centre
    // foot stands this far off its own footprint, forward and inward, toward it.
    public static TheoryData<ClearanceInput> DataFor_GivenANeighbouringLegInTheWay_WhenNext_ThenTheStepIsShortenedOrWaits() =>
    [
        new("far enough: the whole step", CentreX: 0.06, CentreY: -0.04, LandingXExpected: 0.17),
        new("in the way of the whole step: three quarters of it", 0.08, -0.08, 0.176),
        new("in the way of every step: no lift", 0.1, -0.08, null),
    ];

    [Theory]
    [MemberData(nameof(DataFor_GivenANeighbouringLegInTheWay_WhenNext_ThenTheStepIsShortenedOrWaits))]
    public void GivenANeighbouringLegInTheWay_WhenNext_ThenTheStepIsShortenedOrWaits(ClearanceInput input)
    {
        // Given: walking backward, the left centre leg held on the ground by its other neighbour's swing.
        var twist = Forward(-5);
        var standing = StandingAt(
            (MaydayLegId.LeftFront, 0.03, 0), (MaydayLegId.LeftCenter, input.CentreX, input.CentreY));
        var back = Footprints[MaydayLegId.LeftBack];
        var held = new SwingingLeg(
            SwingPath.Between(back, back, TimeSpan.FromSeconds(0.8), Parameters),
            TimeSpan.Zero,
            standing.Legs.LB.LastCommandedPosture);
        var state = standing.WithLeg(MaydayLegId.LeftBack, held) with
        {
            Ramp = TwistRamp.AtRest.Next(twist, TimeSpan.FromSeconds(5), Parameters),
            BodySpeedFactor = 1,
        };

        // When
        // Only the clearance is at stake, not the robot's balance.
        var result = WalkingCore.Next(
            state, GoalOf(twist), Dt, GaitReach.WithStabilityMargin(Length.FromNanometers(1)), Regions, Reach, FastJoints);

        // Then
        var swing = (result.State.Legs.LF as SwingingLeg)?.Swing;
        Assert.Equal(input.LandingXExpected, swing is null ? null : Math.Round(swing.Landing.X.Meters, 3));
        Assert.Equal(swing is null ? Block.LegClearance : Block.None, result.Status.Legs.LF.BlockedBy);
    }

    public record LiftHeightInput(TestId Id, double BodyHeight, double LimitRevolutionsPerSecond, double HeightExpected)
    {
        public override string ToString() => Id;
    }

    // The fake reach ends just below the mounts, and its tibia turns one revolution per metre the foot rises.
    public static TheoryData<LiftHeightInput> DataFor_GivenRoomAndJointSpeed_WhenAFootLifts_ThenItRisesAsHighAsTheyAllow() =>
    [
        new("room and fast joints: the lift height", BodyHeight: 0.08, LimitRevolutionsPerSecond: 10, HeightExpected: 0.045),
        new("a low body: as high as the leg reaches", 0.05, 10, 0.04),
        new("slow joints: lower rather than much slower", 0.08, 0.35, 0.035),
    ];

    [Theory]
    [MemberData(nameof(DataFor_GivenRoomAndJointSpeed_WhenAFootLifts_ThenItRisesAsHighAsTheyAllow))]
    public void GivenRoomAndJointSpeed_WhenAFootLifts_ThenItRisesAsHighAsTheyAllow(LiftHeightInput input)
    {
        // Given
        var lean = Transform.FromXyz(new Xyz(0, 0, input.BodyHeight));
        var state = StandingAt((MaydayLegId.LeftFront, 0.03, 0)) with { AppliedLean = lean };

        // When
        var result = Next(
            state, GoalOf(Twist.Zero, lean), RotationalSpeed.FromRevolutionsPerSecond(input.LimitRevolutionsPerSecond));

        // Then
        var lifted = result.State.Legs[SwingingLegs(result.State).First()];
        Assert.Equal(input.HeightExpected, ((SwingingLeg)lifted).Swing.Height.Meters, 1e-9);
    }

    [Theory]
    [InlineData(1.01, true)]
    [InlineData(2, false)]
    public void GivenAFootRisingAtItsFastest_WhenTheGoalSinksTheBody_ThenTheLeanWaitsIfAJointWouldTurnTooFast(
        double shareOfTheSwingsTurn, bool heldExpected)
    {
        // Given: the leg opposite the next to lift in a swing in place, a quarter through; the joint speed limit just
        // above, or well above, what it needs.
        var foot = Footprints[MaydayLegId.RightBack];
        var swing = SwingPath.Between(foot, foot, TimeSpan.FromSeconds(0.8), Parameters);
        var sinceLift = TimeSpan.FromSeconds(0.15);
        MaydayLegPosture PostureAt(TimeSpan t) => Reach.PostureFor(
            MaydayLegId.RightBack,
            InLegFrame(MaydayLegId.RightBack, swing.PositionAt(t), StandingLean),
            MaydayLegPosture.Standing);
        var state = StandingAt().WithLeg(
            MaydayLegId.RightBack, new SwingingLeg(swing, sinceLift, PostureAt(sinceLift)));
        var turn = PostureAt(sinceLift + Dt).TibiaAngle - PostureAt(sinceLift).TibiaAngle;
        var limit = RotationalSpeed.FromRevolutionsPerSecond(
            shareOfTheSwingsTurn * turn.Revolutions / Dt.TotalSeconds);

        // When
        // Only the joint speed is at stake, not the robot's balance.
        var result = WalkingCore.Next(
            state, GoalOf(Twist.Zero, Transform.FromXyz(new Xyz(0, 0, 0.07))), Dt,
            GaitReach.WithStabilityMargin(Length.FromNanometers(1)), Regions, Reach, limit);

        // Then
        Assert.Equal(heldExpected, result.Status.LeanHeld);
        Assert.Equal(heldExpected, result.State.AppliedLean == StandingLean);
    }

    public record JointSpeedInput(TestId Id, double LimitRevolutionsPerSecond, string SwingExpected)
    {
        public override string ToString() => Id;
    }

    // A 0.03 m step home at zero twist has a nominal swing of 0.3 s, whose lowest lift, 0.03 m, turns the fake tibia
    // up to about 0.02 rev per 0.05 s sample; over 0.8 s, under 0.008 rev.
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
    public void GivenASwingThatOnlyKeepsInReachBetweenTicks_WhenItIsLengthened_ThenItIsInReachAtEveryTick()
    {
        // Given: a step of 0.35 s, whose ticks miss its highest point by 0.0007 m; the body so low that only that point
        // is above the hard region; and joints just too slow for 0.35 s, but not for 0.4 s, whose ticks hit the point.
        var lean = Transform.FromXyz(new Xyz(0, 0, 0.0375));
        var distance = Parameters.SettleSpeed.MetersPerSecond * 0.35;
        var low = MaydayLegId.AllLegIds.Select(l =>
        {
            var offset = Stance.GetFootprintInGroundFrameFor(l, GaitReach.LowStanceWidth) - Footprints[l];
            return (l, offset.X.Meters, offset.Y.Meters - (l == MaydayLegId.LeftCenter ? distance : 0));
        }).ToArray();
        var standing = StandingAt(low);
        var foot = ((GroundedLeg)standing.Legs.LC).Position;
        var posture = Reach.PostureFor(
            MaydayLegId.LeftCenter, InLegFrame(MaydayLegId.LeftCenter, foot, lean), MaydayLegPosture.Standing);
        var state = standing.WithLeg(MaydayLegId.LeftCenter, new GroundedLeg(foot, posture)) with { AppliedLean = lean };

        // When
        var result = Next(state, GoalOf(Twist.Zero, lean), RotationalSpeed.FromRevolutionsPerSecond(0.33));

        // Then
        var swing = Assert.IsType<SwingingLeg>(result.State.Legs.LC).Swing;
        Assert.True(swing.Duration > TimeSpan.FromSeconds(0.35), $"The swing lasts {swing.Duration}.");
        Assert.All(swing.PositionsFrom(TimeSpan.Zero, Dt), p => Assert.True(
            Regions.InHard(MaydayLegId.LeftCenter, InLegFrame(MaydayLegId.LeftCenter, p, lean)), $"{p} is out of reach."));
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

    [Fact]
    public void GivenALandingPointTooNearAnotherLeg_WhenNext_ThenTheSwingIsNotReAimedThere()
    {
        // Given: the left front foot lifted 0.07 m past its footprint to land 0.05 m past it, though at zero twist it
        // lands on it; the left centre foot stands beside that footprint.
        var lift = Footprints[MaydayLegId.LeftFront] + new Xyz(0.07, 0, 0);
        var swing = SwingPath.Between(lift, lift - new Xyz(0.02, 0, 0), TimeSpan.FromSeconds(0.5), Parameters);
        var standing = StandingAt((MaydayLegId.LeftCenter, 0.12, -0.08));
        var state = standing.WithLeg(MaydayLegId.LeftFront, new SwingingLeg(swing, Dt, standing.Legs.LF.LastCommandedPosture));

        // When
        var result = Next(state, GoalOf(Twist.Zero));

        // Then
        Assert.Equal(swing.Landing, Assert.IsType<SwingingLeg>(result.State.Legs.LF).Swing.Landing);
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
    public void GivenWalking_WhenTheGoalLeans_ThenTheLeanMovesTowardIt()
    {
        // Given: walking forward at 2 cm/s.
        var walking = TickFor(StandingAt(), GoalOf(Forward(2)), TimeSpan.FromSeconds(1)).Last().State;
        var goalLean = StandingLean with { Xyz = StandingLean.Xyz + new Xyz(0.01, 0, 0) };

        // When
        var results = TickFor(walking, GoalOf(Forward(2), goalLean, TimeSpan.FromSeconds(1)), TimeSpan.FromSeconds(3));

        // Then: it moves toward the goal and never past it. It may pause while few feet hold the body, so it need
        // not arrive.
        var shifts = results.Select(r => (r.Status.AppliedLean.Xyz.X - StandingLean.Xyz.X).Meters).ToList();
        Assert.All(shifts.Zip(shifts.Skip(1)), p => Assert.InRange(p.Second, p.First - 1e-9, 0.01 + 1e-9));
        Assert.True(shifts.Last() > 0.005, $"The lean moved {shifts.Last()} m of the 0.01 m.");
    }

    [Fact]
    public void GivenAFootAtTheEdgeOfItsHardRegion_WhenTheGoalLeansItOut_ThenTheLeanIsHeldAndReported()
    {
        // Given: the left centre leg faces +y, its foot at the last millimetre of its hard region outward. A lean
        // toward -y moves it farther out.
        var offset = Enumerable.Range(0, 200)
            .Select(mm => mm / 1000.0)
            .TakeWhile(y => Regions.InHard(
                MaydayLegId.LeftCenter,
                InLegFrame(MaydayLegId.LeftCenter, Footprints[MaydayLegId.LeftCenter] + new Xyz(0, y, 0), StandingLean)))
            .Last();
        var state = StandingAt((MaydayLegId.LeftCenter, 0, offset));
        var goalLean = StandingLean with { Xyz = StandingLean.Xyz + new Xyz(0, -0.02, 0) };

        // When: a tick of 0.1 s, in which the 2 cm/s rate moves the lean 2 mm.
        var result = WalkingCore.Next(
            state, GoalOf(Twist.Zero, goalLean, TimeSpan.FromSeconds(1)), 2 * Dt, Parameters, Regions, Reach, FastJoints);

        // Then
        Assert.True(result.Status.LeanHeld);
        Assert.Equal(StandingLean, result.Status.AppliedLean);
    }

    [Fact]
    public void GivenStanding_WhenTheGoalIsLowWithATwist_ThenTheFeetStepWiderAndTheBodySinksWithoutWalking()
    {
        // Given
        var low = StandingLean with { Xyz = new Xyz(0, 0, 0.04) };

        // When
        var results = TickFor(StandingAt(), GoalOf(Forward(2), low, TimeSpan.Zero), TimeSpan.FromSeconds(10));

        // Then
        Assert.All(results, r => Assert.Equal(Some(GaitReach.LowStanceWidth), r.Status.AppliedStanceWidth));
        Assert.All(results, r => Assert.Equal(Twist.Zero, r.Status.AchievedTwist));
        Assert.All(results, r => Assert.True(r.Status.TwistClamped));
        Assert.Equal(low.Xyz, results.Last().Status.AppliedLean.Xyz, new XyzComparer(1e-9));
        Assert.All(MaydayLegId.AllLegIds, l =>
        {
            var grounded = Assert.IsType<GroundedLeg>(results.Last().State.Legs[l]);
            var footprint = Stance.GetFootprintInGroundFrameFor(l, GaitReach.LowStanceWidth);
            Assert.True(HorizontalDistance(grounded.Position, footprint) < 1e-9, $"{l} is at its low footprint");
        });
    }

    [Theory]
    [InlineData(2, 0, true)]
    [InlineData(0, 0.01, true)]
    [InlineData(0, 0, false)]
    public void GivenALeanBelowTheLowWalkingHeight_WhenNext_ThenTheStanceWidensOnlyForAGoalThatMoves(
        double forwardCmPerS, double yawRevPerS, bool widens)
    {
        // Given
        var lean = StandingLean with { Xyz = new Xyz(0, 0, GaitReach.LowWalkingHeight.Meters - 0.001) };
        var twist = Forward(forwardCmPerS) with
        {
            Rpy = RpySpeed.Zero with { Y = RotationalSpeed.FromRevolutionsPerSecond(yawRevPerS) },
        };

        // When
        var result = TickFor(StandingAt(), GoalOf(twist, lean, TimeSpan.Zero), Dt).Last();

        // Then
        Assert.Equal(Some(widens ? GaitReach.LowStanceWidth : GaitReach.StanceWidth), result.Status.AppliedStanceWidth);
        Assert.False(result.Status.TwistClamped);
    }

    [Fact]
    public void GivenALowBody_WhenTheGoalRises_ThenTheFeetStayWideUntilItHasRisenAndThenStepToTheGoalsWidth()
    {
        // Given
        var low = StandingLean with { Xyz = new Xyz(0, 0, 0.04) };
        var sitting = TickFor(StandingAt(), GoalOf(Twist.Zero, low, TimeSpan.Zero), TimeSpan.FromSeconds(10)).Last().State;

        // When
        var results = TickFor(sitting, GoalOf(Twist.Zero, StandingLean, TimeSpan.Zero), TimeSpan.FromSeconds(10));

        // Then: each tick's width follows from the height the tick before left.
        var heights = results.Select(r => r.State.AppliedLean.Xyz.Z).Prepend(sitting.AppliedLean.Xyz.Z);
        Assert.All(results.Zip(heights), p => Assert.Equal(
            Some(p.Second < Parameters.LowBodyHeight ? GaitReach.LowStanceWidth : GaitReach.StanceWidth),
            p.First.Status.AppliedStanceWidth));
        Assert.Equal(StandingLean.Xyz, results.Last().Status.AppliedLean.Xyz, new XyzComparer(1e-9));
        Assert.All(MaydayLegId.AllLegIds, l => Assert.True(
            HorizontalDistance(((GroundedLeg)results.Last().State.Legs[l]).Position, Footprints[l]) < 1e-9, $"{l} is home"));
    }

    [Fact]
    public void GivenAFootWhereItCannotReachUnderALowGoal_WhenTicking_ThenTheBodyWaitsAtTheLowBodyHeightUntilItHasSteppedIn()
    {
        // Given: the body leaning toward -x at the goal, where the left front foot, ahead of its footprint, is out of
        // reach, but not yet at the standing lean.
        var leg = MaydayLegId.LeftFront;
        var offset = Enumerable.Range(0, 200)
            .Select(mm => mm / 1000.0)
            .TakeWhile(x => Regions.InHard(
                leg, InLegFrame(leg, Footprints[leg] + new Xyz(x, 0, 0), StandingLean)))
            .Last();
        var state = StandingAt((leg, offset, 0));
        var foot = ((GroundedLeg)state.Legs[leg]).Position;
        var low = Transform.FromXyz(new Xyz(-0.03, 0, 0.04));
        Assert.False(Regions.InHard(leg, InLegFrame(leg, foot, low)), "The foot is in reach at the goal.");

        // When
        var results = TickFor(state, GoalOf(Twist.Zero, low, TimeSpan.Zero), TimeSpan.FromSeconds(10));

        // Then
        var allReach = results.FindIndex(r => MaydayLegId.AllLegIds.All(l =>
            r.State.Legs[l] is GroundedLeg g && Regions.InHard(l, InLegFrame(l, g.Position, low))));
        Assert.True(allReach > 0, "The feet never all stood in reach.");
        Assert.All(results.Take(allReach), r => Assert.True(
            r.Status.AppliedLean.Xyz.Z >= Parameters.LowBodyHeight, $"Sank to {r.Status.AppliedLean.Xyz.Z}."));
        Assert.Equal(low.Xyz.Z.Meters, results.Last().Status.AppliedLean.Xyz.Z.Meters, 1e-9);
    }

    [Fact]
    public void GivenAFootHeldInTheAirOverItsFootprint_WhenTheGoalLeans_ThenItStepsDownBeforeTheLeanMoves()
    {
        // Given
        var leg = MaydayLegId.LeftFront;
        var standing = StandingAt();
        var state = standing.WithLeg(leg, new GroundedLeg(
            Footprints[leg] with { Z = Length.FromMeters(0.03) }, standing.Legs[leg].LastCommandedPosture));
        var goalLean = StandingLean with { Xyz = StandingLean.Xyz + new Xyz(0, 0, 0.01) };
        // A leg in the air cannot lift another tick, so its neighbours keep it up for the first one.
        state = state.WithLeg(MaydayLegId.LeftCenter, new SwingingLeg(
            SwingPath.Between(
                Footprints[MaydayLegId.LeftCenter], Footprints[MaydayLegId.LeftCenter], 3 * Dt, Parameters),
            TimeSpan.Zero, standing.Legs.LC.LastCommandedPosture));

        // When
        var results = TickFor(state, GoalOf(Twist.Zero, goalLean, TimeSpan.Zero), TimeSpan.FromSeconds(3));

        // Then
        var lifted = results.FindIndex(r => r.State.Legs[leg] is SwingingLeg);
        Assert.True(lifted > 0, "The foot lifted at once, or never.");
        Assert.All(results.Take(lifted), r => Assert.True(r.Status.LeanHeld));
        Assert.Equal(Footprints[leg], Assert.IsType<GroundedLeg>(results.Last().State.Legs[leg]).Position);
        Assert.Equal(goalLean.Xyz, results.Last().Status.AppliedLean.Xyz, new XyzComparer(1e-9));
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
}
