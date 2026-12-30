using JetBrains.Annotations;
using LanguageExt;
using Mayday.Domain;
using Mayday.Domain.MotionPlanning;
using Mayday.Domain.MotionPlanning.Internal.Gait;
using RobotDomain.Geometry;
using TestSupport;
using UnitsNet;
using Xunit;
using static LanguageExt.Prelude;
using Length = UnitsNet.Length;

namespace MaydayTests.Unit.Domain.MotionPlanning.Internal.Gait;

[TestSubject(typeof(BodySpeedLimit))]
public class BodySpeedLimitTests
{
    static readonly WalkingParameters Parameters = WalkingParameters.Default;

    public record TestInput(
        TestId Id,
        (MaydayLegId LegId, double HardTravelCm, double DriftCmPerS)[] Legs,
        double FactorExpected,
        Option<MaydayLegId> LimitingLegExpected)
    {
        public override string ToString() => Id;
    }

    // At 0.05 m/s a foot drifts 0.04 m during the longest swing of 0.8 s and 0.0075 m during the shortest ramp of 0.3 s.
    public static TheoryData<TestInput> DataFor_GivenGroundedLegs_WhenFor_ThenTheLegWithTheLeastRoomSetsTheFactor() =>
    [
        new("no leg drifts: no limit", [(MaydayLegId.LeftFront, 1, 0)], 1, None),
        new("room for the swing, braking and the margin: no limit", [(MaydayLegId.LeftFront, 5.26, 5)], 1, None),
        new("travel of the margin: stop", [(MaydayLegId.LeftFront, 0.5, 5)], 0, Some(MaydayLegId.LeftFront)),
        new("no travel: stop", [(MaydayLegId.LeftFront, 0, 5)], 0, Some(MaydayLegId.LeftFront)),
        new("in between: in proportion", [(MaydayLegId.LeftFront, 2.875, 5)], 0.5, Some(MaydayLegId.LeftFront)),
        new(
            "several legs: the least room",
            [(MaydayLegId.LeftFront, 2.875, 5), (MaydayLegId.RightBack, 1.6875, 5), (MaydayLegId.LeftCenter, 1, 0)],
            0.25,
            Some(MaydayLegId.RightBack)),
    ];

    [Theory]
    [MemberData(nameof(DataFor_GivenGroundedLegs_WhenFor_ThenTheLegWithTheLeastRoomSetsTheFactor))]
    public void GivenGroundedLegs_WhenFor_ThenTheLegWithTheLeastRoomSetsTheFactor(TestInput input)
    {
        // Given
        var legs = input.Legs.Select(l => (
            l.LegId, Length.FromCentimeters(l.HardTravelCm), Speed.FromCentimetersPerSecond(l.DriftCmPerS)));

        // When
        var limit = BodySpeedLimit.For(legs, Forward(Speed.FromMetersPerSecond(0.05)), Parameters);

        // Then
        Assert.Equal(input.FactorExpected, limit.Factor, 1e-9);
        Assert.Equal(input.LimitingLegExpected, limit.LimitingLeg);
    }

    [Theory]
    [InlineData(0.03, 0.05)]
    [InlineData(0.03, 0.2)]
    [InlineData(0.03, 1)]
    [InlineData(0.08, 0.08)] // Room to walk so fast that braking takes longer than the shortest ramp.
    public void GivenAFootNearItsEdge_WhenForAFasterTwist_ThenTheBodyStillStopsJustInTimeAndMovesNoSlower(
        double travelMeters, double metersPerSecond)
    {
        // Given
        var travel = Length.FromMeters(travelMeters);
        var commanded = Speed.FromMetersPerSecond(metersPerSecond);

        // When
        var factor = BodySpeedLimit.For([(MaydayLegId.LeftFront, travel, commanded)], Forward(commanded), Parameters).Factor;

        // Then: the longest swing at that share, then a ramp to rest over its own duration.
        var speed = commanded * factor;
        var braking = Math.Max(
            Parameters.MinRampDuration.TotalSeconds,
            speed.MetersPerSecond / Parameters.AverageLinearAcceleration.MetersPerSecondSquared);
        var moved = Length.FromMeters(
            speed.MetersPerSecond * (Parameters.MaxSwingDuration.TotalSeconds + braking / 2));
        Assert.Equal((travel - BodySpeedLimit.Margin).Meters, moved.Meters, 1e-8); // The braking time is whole 100 ns.
    }

    static Twist Forward(Speed speed) => new(XyzSpeed.Zero with { X = speed }, RpySpeed.Zero);
}
