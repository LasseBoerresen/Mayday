using JetBrains.Annotations;
using Mayday.Domain.MotionPlanning;
using Mayday.Domain.MotionPlanning.Internal.Gait;
using RobotDomain.Geometry;
using TestSupport;
using UnitsNet;
using Xunit;

namespace MaydayTests.Unit.Domain.MotionPlanning.Internal.Gait;

[TestSubject(typeof(Stability))]
public class StabilityTests
{
    static readonly WalkingParameters Parameters = WalkingParameters.Default;
    static readonly TimeSpan SampleInterval = TimeSpan.FromMilliseconds(50);

    // Two front feet 5 cm ahead of the origin and one back foot: the front edge is the nearest, 5 cm ahead.
    static readonly Xyz[] Feet = [new(0.05, 0.2, 0), new(0.05, -0.2, 0), new(-0.2, 0, 0)];

    static readonly Twist Forward5CmPerS =
        new(new XyzSpeed(Speed.FromCentimetersPerSecond(5), Speed.Zero, Speed.Zero), RpySpeed.Zero);

    [Fact]
    public void GivenLeanAndCentreOfMassOffset_WhenCenterOfMass_ThenIsTheOffsetCarriedByTheLean()
    {
        // Given: a lean shifted 1 cm forward and yawed a quarter turn, the centre of mass 2 cm ahead of the origin.
        var lean = new Transform(new Xyz(0.01, 0, 0.1), Q.FromRpy(new Rpy(0, 0, 0.25)));
        var parameters = WithCentreOfMassOffset(new Xyz(0.02, 0, 0));

        // When
        var centreOfMass = Stability.CenterOfMass(lean, parameters);

        // Then: the quarter turn carries the offset to the left.
        Assert.True(
            (centreOfMass - new Xyz(0.01, 0.02, 0.1)).Length.Meters < 1e-6, $"The centre of mass is at {centreOfMass}.");
    }

    public record MarginInput(TestId Id, double SwingSeconds, double MarginExpectedCm, bool PassesExpected)
    {
        public override string ToString() => Id;
    }

    // At 5 cm/s forward the feet ride back 1 cm every 0.2 s, so the front edge nears the centre of mass.
    public static TheoryData<MarginInput> DataFor_GivenBodyWalkingForward_WhenMarginOverSwing_ThenIsTheSmallestAlongIt() =>
    [
        new("standing still: the margin now", SwingSeconds: 0, MarginExpectedCm: 5, PassesExpected: true),
        new("a swing that leaves 3.0 cm passes", 0.4, 3.0, true),
        new("a swing that leaves 2.9 cm fails", 0.42, 2.9, false),
    ];

    [Theory]
    [MemberData(nameof(DataFor_GivenBodyWalkingForward_WhenMarginOverSwing_ThenIsTheSmallestAlongIt))]
    public void GivenBodyWalkingForward_WhenMarginOverSwing_ThenIsTheSmallestAlongIt(MarginInput input)
    {
        // Given
        var duration = TimeSpan.FromSeconds(input.SwingSeconds);

        // When
        var margin = Stability.MarginOverSwing(
            Feet, duration, Forward5CmPerS, Transform.Zero, Parameters, SampleInterval);

        // Then
        Assert.Equal(input.MarginExpectedCm, margin.Centimeters, 1e-9);
        Assert.Equal(input.PassesExpected, margin >= Parameters.StabilityMargin - Length.FromNanometers(1));
    }

    [Fact]
    public void GivenLeanShiftedTowardAnEdge_WhenMarginOverSwing_ThenTheMarginShrinksByTheShift()
    {
        // Given
        var lean = Transform.FromXyz(new Xyz(0.01, 0, 0.1));

        // When
        var margin = Stability.MarginOverSwing(Feet, TimeSpan.Zero, Twist.Zero, lean, Parameters, SampleInterval);

        // Then
        Assert.Equal(4, margin.Centimeters, 1e-9);
    }

    static WalkingParameters WithCentreOfMassOffset(Xyz offset)
    {
        var d = WalkingParameters.Default;
        return new WalkingParameters(
            d.StanceWidthRange, d.LowBodyHeight, d.LowStanceWidth, d.LowWalkingHeight, d.LiftHeight, d.VHalf, d.MinimumStep, d.MaxStepLength, d.SettleTolerance, d.SwingToDriftRatio,
            d.SettleSpeed, d.MinSwingDuration, d.MaxSwingDuration, d.MaxLegsInAir, d.StabilityMargin, offset,
            d.SoftRegionMargin, d.AverageLinearAcceleration, d.AverageAngularAcceleration, d.MinRampDuration,
            d.MaxSpeed, d.MaxTurnRate, d.LeanShiftRate, d.LeanRotationRate, d.JointSpeedHeadroom);
    }
}
