using JetBrains.Annotations;
using LanguageExt;
using Mayday.Domain;
using Mayday.Domain.MotionPlanning;
using Mayday.Domain.MotionPlanning.Internal.Gait;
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
    static readonly Length Allowance = Length.FromCentimeters(1.5);

    public record TestInput(
        TestId Id,
        (MaydayLegId LegId, double HardTravelCm, double DriftCmPerS)[] Legs,
        double FactorExpected,
        Option<MaydayLegId> LimitingLegExpected)
    {
        public override string ToString() => Id;
    }

    // Default MaxSwingDuration 0.8 s: at 5 cm/s a foot drifts 4 cm during the longest swing.
    public static TheoryData<TestInput> DataFor_GivenGroundedLegs_WhenFor_ThenTheLegWithTheLeastRoomSetsTheFactor() =>
    [
        new("no leg drifts: no limit", [(MaydayLegId.LeftFront, 1, 0)], 1, None),
        new("room for the longest swing and the allowance: no limit", [(MaydayLegId.LeftFront, 6, 5)], 1, None),
        new("travel of the allowance: stop", [(MaydayLegId.LeftFront, 1.5, 5)], 0, Some(MaydayLegId.LeftFront)),
        new("travel below the allowance: stop", [(MaydayLegId.LeftFront, 0.5, 5)], 0, Some(MaydayLegId.LeftFront)),
        new("in between: in proportion", [(MaydayLegId.LeftFront, 3.5, 5)], 0.5, Some(MaydayLegId.LeftFront)),
        new(
            "several legs: the least room",
            [(MaydayLegId.LeftFront, 3.5, 5), (MaydayLegId.RightBack, 2.5, 5), (MaydayLegId.LeftCenter, 1, 0)],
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
        var limit = BodySpeedLimit.For(legs, Allowance, Parameters);

        // Then
        Assert.Equal(input.FactorExpected, limit.Factor, 1e-9);
        Assert.Equal(input.LimitingLegExpected, limit.LimitingLeg);
    }

    [Fact]
    public void GivenDefaultParameters_WhenBrakingAllowance_ThenIsWhatTheFarthestFootMovesWhileBraking()
    {
        // Given: 0.3 s, the shortest ramp, to brake from 5 cm/s and 0.03 rev/s; the farthest footprint 26.88 cm out.
        var farthest = Length.FromCentimeters(26.88);

        // When
        var allowance = BodySpeedLimit.BrakingAllowance(Parameters, farthest);

        // Then: (5 cm/s + 0.03 · 2π rad/s · 26.88 cm) · 0.3 s / 2.
        Assert.Equal((5 + 0.03 * 2 * Math.PI * 26.88) * 0.3 / 2, allowance.Centimeters, 1e-9);
    }
}
