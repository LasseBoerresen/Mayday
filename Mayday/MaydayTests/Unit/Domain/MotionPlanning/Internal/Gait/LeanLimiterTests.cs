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
using Length = UnitsNet.Length;

namespace MaydayTests.Unit.Domain.MotionPlanning.Internal.Gait;

[TestSubject(typeof(LeanLimiter))]
public class LeanLimiterTests
{
    static readonly WalkingParameters Parameters = WalkingParameters.Default;
    static readonly TimeSpan Dt = TimeSpan.FromMilliseconds(50);
    static readonly Transform StandingLean = GaitReach.StandingLean;
    static readonly LegRegions Regions = GaitReach.Regions;
    static readonly MaydayLegPosture AnyPosture = MaydayLegPosture.Standing;

    static readonly Dictionary<MaydayLegId, Xyz> Footprints = MaydayLegId.AllLegIds.ToDictionary(
        l => l, l => Stance.GetFootprintInGroundFrameFor(l, GaitReach.StanceWidth));

    static Dictionary<MaydayLegId, LegState> StandingOnFootprints() =>
        MaydayLegId.AllLegIds.ToDictionary(l => l, LegState (l) => new GroundedLeg(Footprints[l], AnyPosture));

    static Transform Shifted(double xCm, double yCm) =>
        StandingLean with { Xyz = StandingLean.Xyz + new Xyz(xCm / 100, yCm / 100, 0) };

    [Fact]
    public void GivenStandingOnTheFootprints_WhenNext_ThenTakesTheStepTowardTheGoal()
    {
        // Given
        var goal = Shifted(2, 0);

        // When
        var (lean, held) = LeanLimiter.Next(
            StandingLean, goal, TimeSpan.FromSeconds(2), Dt, StandingOnFootprints(), None, Regions, Parameters, Dt);

        // Then
        Assert.False(held);
        Assert.Equal(LeanLimiter.Step(StandingLean, goal, TimeSpan.FromSeconds(2), Dt, Parameters), lean);
        Assert.NotEqual(StandingLean, lean);
    }

    [Fact]
    public void GivenNothingLimits_WhenTickedUntilTheGoalIsDue_ThenArrivesAtTheGoalAtItsArrivalTime()
    {
        // Given: 1 cm and 0.01 rev of pitch in 1 s, within the rates.
        var goal = new Transform(Shifted(1, 0).Xyz, Q.FromRpy(new Rpy(0, 0.01, 0)));
        var arrival = TimeSpan.FromSeconds(1);
        var lean = StandingLean;
        var heldAtAll = false;

        // When
        for (var t = TimeSpan.Zero; t < arrival; t += Dt)
        {
            var (next, held) = LeanLimiter.Next(
                lean, goal, arrival - t, Dt, StandingOnFootprints(), None, Regions, Parameters, Dt);
            (lean, heldAtAll) = (next, heldAtAll || held);
        }

        // Then
        Assert.False(heldAtAll);
        Assert.True((lean.Xyz - goal.Xyz).Length.Meters < 1e-9, $"The lean ends at {lean.Xyz}.");
        // Q rotates in float: the angle of a rotation near the identity rounds to a few 1e-4 rev.
        Assert.True((lean - goal).Q.Angle.Revolutions < 1e-3, $"The lean ends {(lean - goal).Q.Angle.Revolutions} rev off.");
    }

    [Fact]
    public void GivenAGoalDueAlready_WhenStepping_ThenEndsExactlyAtTheGoal()
    {
        // Given: tilted leans, whose steps are turned and turned back in float, from many heights.
        var goal = Transform.FromXyz(new Xyz(0, 0, 0.09));
        var tilted = Q.FromRpy(new Rpy(0.01, 0.005, 0));
        var leans = Enumerable.Range(0, 60).Select(mm => new Transform(new Xyz(0, 0, 0.0607 + mm / 1000.0), tilted)).ToList();

        // When: 0.02 m/s takes at most 1.5 s.
        for (var t = TimeSpan.Zero; t < TimeSpan.FromSeconds(2); t += Dt)
            leans = leans.Select(l => LeanLimiter.Step(l, goal, TimeSpan.Zero, Dt, Parameters)).ToList();

        // Then
        Assert.All(leans, l => Assert.Equal(goal, l));
    }

    [Fact]
    public void GivenTheLeanAtItsGoal_WhenNext_ThenStaysAndIsNotHeld()
    {
        // Given
        var lean = StandingLean;

        // When
        var (next, held) = LeanLimiter.Next(
            lean, lean, TimeSpan.FromSeconds(1), Dt, StandingOnFootprints(), None, Regions, Parameters, Dt);

        // Then
        Assert.Equal(lean, next);
        Assert.False(held);
    }

    public record ReachInput(TestId Id, bool Swinging)
    {
        public override string ToString() => Id;
    }

    public static TheoryData<ReachInput> DataFor_GivenFootAtTheEdgeOfItsHardRegion_WhenTheLeanMovesItOut_ThenTheLeanIsHeld() =>
    [
        new("a grounded foot", Swinging: false),
        new("a swing landing there", Swinging: true),
    ];

    [Theory]
    [MemberData(nameof(DataFor_GivenFootAtTheEdgeOfItsHardRegion_WhenTheLeanMovesItOut_ThenTheLeanIsHeld))]
    public void GivenFootAtTheEdgeOfItsHardRegion_WhenTheLeanMovesItOut_ThenTheLeanIsHeld(ReachInput input)
    {
        // Given: the left centre leg faces +y; its foot at the last millimetre of its hard region outward. Shifting the
        // body toward -y moves the foot outward in the leg's frame, 2 mm in a 0.1 s tick at the 2 cm/s rate.
        var edge = OutermostInHard(MaydayLegId.LeftCenter);
        var legs = StandingOnFootprints();
        legs[MaydayLegId.LeftCenter] = input.Swinging
            ? new SwingingLeg(
                SwingPath.Between(Footprints[MaydayLegId.LeftCenter], edge, TimeSpan.FromSeconds(0.5), Parameters),
                TimeSpan.FromSeconds(0.1),
                AnyPosture)
            : new GroundedLeg(edge, AnyPosture);
        var dt = TimeSpan.FromSeconds(0.1);

        // When
        var outward = LeanLimiter.Next(
            StandingLean, Shifted(0, -2), TimeSpan.FromSeconds(0.5), dt, legs, None, Regions, Parameters, dt);
        var inward = LeanLimiter.Next(
            StandingLean, Shifted(0, 2), TimeSpan.FromSeconds(0.5), dt, legs, None, Regions, Parameters, dt);

        // Then
        Assert.Equal((StandingLean, true), outward);
        Assert.False(inward.Held);
    }

    public record StabilityInput(TestId Id, double ShiftXCm, bool HeldExpected)
    {
        public override string ToString() => Id;
    }

    // With the left front leg left out, the nearest edge of the support area runs from the left centre foot to the
    // right front foot, ahead of the centre of mass and to its left.
    public static TheoryData<StabilityInput> DataFor_GivenMarginJustMetWithoutNextLegToLift_WhenLeanShifts_ThenOnlyAShiftTowardItsGapIsHeld() =>
    [
        new("toward the gap: held", ShiftXCm: 2, HeldExpected: true),
        new("away from the gap: applied", ShiftXCm: -2, HeldExpected: false),
    ];

    [Theory]
    [MemberData(nameof(DataFor_GivenMarginJustMetWithoutNextLegToLift_WhenLeanShifts_ThenOnlyAShiftTowardItsGapIsHeld))]
    public void GivenMarginJustMetWithoutNextLegToLift_WhenLeanShifts_ThenOnlyAShiftTowardItsGapIsHeld(
        StabilityInput input)
    {
        // Given: a stability margin 0.5 mm below what the standing centre of mass has without the left front foot.
        var legs = StandingOnFootprints();
        var margin = SupportArea.Of(Footprints.Where(f => f.Key != MaydayLegId.LeftFront).Select(f => f.Value))
            .SignedDistance(Stability.CenterOfMass(StandingLean, Parameters));
        var parameters = WithStabilityMargin(margin - Length.FromMillimeters(0.5));

        // When
        var (lean, held) = LeanLimiter.Next(
            StandingLean,
            Shifted(input.ShiftXCm, 0),
            TimeSpan.FromSeconds(1),
            Dt,
            legs,
            Some(MaydayLegId.LeftFront),
            Regions,
            parameters,
            Dt);

        // Then
        Assert.Equal(input.HeldExpected, held);
        Assert.Equal(input.HeldExpected, lean == StandingLean);
    }

    [Theory]
    [MemberData(nameof(DataFor_GivenMarginJustMetWithoutNextLegToLift_WhenLeanShifts_ThenOnlyAShiftTowardItsGapIsHeld))]
    public void GivenMarginAlreadyShortWithoutNextLegToLift_WhenLeanShifts_ThenOnlyAShiftTowardItsGapIsHeld(
        StabilityInput input)
    {
        // Given: a stability margin 5 mm above what the standing centre of mass has without the left front foot, more
        // than a 2 cm shift away from the gap makes up.
        var legs = StandingOnFootprints();
        var margin = SupportArea.Of(Footprints.Where(f => f.Key != MaydayLegId.LeftFront).Select(f => f.Value))
            .SignedDistance(Stability.CenterOfMass(StandingLean, Parameters));
        var parameters = WithStabilityMargin(margin + Length.FromCentimeters(5));

        // When
        var (_, held) = LeanLimiter.Next(
            StandingLean,
            Shifted(input.ShiftXCm, 0),
            TimeSpan.FromSeconds(1),
            Dt,
            legs,
            Some(MaydayLegId.LeftFront),
            Regions,
            parameters,
            Dt);

        // Then
        Assert.Equal(input.HeldExpected, held);
    }

    [Fact]
    public void GivenTheMarginJustMetWithAllFeet_WhenTheLeanShiftsAndNoLegIsNextToLift_ThenItIsApplied()
    {
        // Given: the same margin, which every foot keeps by far.
        var margin = SupportArea.Of(Footprints.Where(f => f.Key != MaydayLegId.LeftFront).Select(f => f.Value))
            .SignedDistance(Stability.CenterOfMass(StandingLean, Parameters));
        var parameters = WithStabilityMargin(margin - Length.FromMillimeters(0.5));

        // When
        var (_, held) = LeanLimiter.Next(
            StandingLean, Shifted(2, 0), TimeSpan.FromSeconds(1), Dt, StandingOnFootprints(), None, Regions,
            parameters, Dt);

        // Then
        Assert.False(held);
    }

    // The point outward from the leg's footprint, along +y in the ground frame, at the last millimetre still in its
    // hard region at the standing lean.
    static Xyz OutermostInHard(MaydayLegId legId)
    {
        bool InHard(Xyz p) => Regions.InHard(legId, (Transform.FromXyz(p) - StandingLean).Xyz.ViewedFrom(legId));
        return Enumerable.Range(0, 200)
            .Select(mm => Footprints[legId] + new Xyz(0, mm / 1000.0, 0))
            .TakeWhile(InHard)
            .Last();
    }

    static WalkingParameters WithStabilityMargin(Length margin)
    {
        var d = WalkingParameters.Default;
        return new WalkingParameters(
            d.StanceWidthRange, d.LowBodyHeight, d.LowStanceWidth, d.LowWalkingHeight, d.LiftHeight, d.VHalf, d.MinimumStep, d.MaxStepLength, d.SettleTolerance, d.SwingToDriftRatio,
            d.SettleSpeed, d.MinSwingDuration, d.MaxSwingDuration, d.MaxLegsInAir, margin, d.CenterOfMassOffset,
            d.SoftRegionMargin, d.AverageLinearAcceleration, d.AverageAngularAcceleration, d.MinRampDuration,
            d.MaxSpeed, d.MaxTurnRate, d.LeanShiftRate, d.LeanRotationRate, d.JointSpeedHeadroom);
    }
}
