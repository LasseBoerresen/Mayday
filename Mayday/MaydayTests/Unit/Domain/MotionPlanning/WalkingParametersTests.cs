using JetBrains.Annotations;
using Mayday.Domain.MotionPlanning;
using RobotDomain.Geometry;
using TestSupport;
using UnitsNet;
using Xunit;

namespace MaydayTests.Unit.Domain.MotionPlanning;

[TestSubject(typeof(WalkingParameters))]
public class WalkingParametersTests
{
    static readonly WalkingParameters D = WalkingParameters.Default;

    [Fact]
    public void GivenDefault_WhenRead_ThenHoldsTheDesignsValues()
    {
        // Given
        var parameters = WalkingParameters.Default;

        // When
        var values = new object[]
        {
            parameters.StanceWidthRange.Min.Meters, parameters.StanceWidthRange.Max.Meters, parameters.LowBodyHeight.Meters, parameters.LowStanceWidth.Meters,
            parameters.LiftHeight.Centimeters, parameters.VHalf.CentimetersPerSecond,
            parameters.MinimumStep.Centimeters, parameters.MaxStepLength.Centimeters,
            parameters.SettleTolerance.Centimeters, parameters.SwingToDriftRatio,
            parameters.SettleSpeed.CentimetersPerSecond, parameters.MinSwingDuration.TotalSeconds,
            parameters.MaxSwingDuration.TotalSeconds, parameters.MaxLegsInAir, parameters.StabilityMargin.Centimeters,
            parameters.CenterOfMassOffset, parameters.SoftRegionMargin.Centimeters,
            parameters.AverageLinearAcceleration.CentimetersPerSecondSquared,
            parameters.AverageAngularAcceleration.RevolutionsPerSecondSquared, parameters.MinRampDuration.TotalSeconds,
            parameters.MaxSpeed.CentimetersPerSecond, parameters.MaxTurnRate.RevolutionsPerSecond,
            parameters.LeanShiftRate.CentimetersPerSecond, parameters.LeanRotationRate.RevolutionsPerSecond,
            parameters.JointSpeedHeadroom.Percent,
        };

        // Then
        Assert.Equal(
            new object[]
            {
                0.21, 0.315, 0.09, 0.25, 3.0, 3.0, 2.0, 8.0, 1.0, 2.5, 10.0, 0.3, 0.8, 2, 3.0, Xyz.Zero, 1.0, 20.0, 0.2, 0.3, 5.0, 0.03, 2.0, 0.05,
                80.0,
            },
            values);
    }

    [Fact]
    public void GivenThreeLegsInAirAndARatioJustAboveOne_WhenCreate_ThenIsValid()
    {
        // Given
        var ratio = 1.01;

        // When
        var parameters = Changed(v => v with { MaxLegsInAir = 3, SwingToDriftRatio = ratio });

        // Then
        Assert.Equal(ratio, parameters.SwingToDriftRatio);
    }

    public record InvalidInput(TestId Id, Func<WalkingParameters> Create, string ParamNameExpected)
    {
        public override string ToString() => Id;
    }

    public static TheoryData<InvalidInput> DataFor_GivenInvalidValue_WhenCreate_ThenThrows() =>
    [
        new(
            "zero least stance width",
            () => Changed(v => v with { StanceWidthRange = (Length.Zero, D.StanceWidthRange.Max) }),
            "stanceWidthRange"),
        new(
            "least stance width above the greatest",
            () => Changed(v => v with
            {
                StanceWidthRange = (D.StanceWidthRange.Max + Length.FromMillimeters(1), D.StanceWidthRange.Max),
            }),
            "stanceWidthRange"),
        new("zero low body height", () => Changed(v => v with { LowBodyHeight = Length.Zero }), "lowBodyHeight"),
        new(
            "low stance width below the least",
            () => Changed(v => v with { LowStanceWidth = D.StanceWidthRange.Min - Length.FromMeters(0.001) }),
            "lowStanceWidth"),
        new(
            "low stance width above the greatest",
            () => Changed(v => v with { LowStanceWidth = D.StanceWidthRange.Max + Length.FromMeters(0.001) }),
            "lowStanceWidth"),
        new(
            "low walking height below the low body height",
            () => Changed(v => v with { LowWalkingHeight = D.LowBodyHeight - Length.FromMeters(0.001) }),
            "lowWalkingHeight"),
        new(
            "lift height below 3 cm",
            () => Changed(v => v with { LiftHeight = Length.FromCentimeters(2.9) }),
            "liftHeight"),
        new("zero VHalf", () => Changed(v => v with { VHalf = Speed.Zero }), "vHalf"),
        new("zero minimum step", () => Changed(v => v with { MinimumStep = Length.Zero }), "minimumStep"),
        new(
            "negative max step length",
            () => Changed(v => v with { MaxStepLength = Length.FromCentimeters(-1) }),
            "maxStepLength"),
        new("zero settle tolerance", () => Changed(v => v with { SettleTolerance = Length.Zero }), "settleTolerance"),
        new(
            "swing-to-drift ratio at the bound for 2 legs",
            () => Changed(v => v with { SwingToDriftRatio = 2.0 }),
            "swingToDriftRatio"),
        new("zero settle speed", () => Changed(v => v with { SettleSpeed = Speed.Zero }), "settleSpeed"),
        new(
            "zero min swing duration",
            () => Changed(v => v with { MinSwingDuration = TimeSpan.Zero }),
            "minSwingDuration"),
        new(
            "zero max swing duration",
            () => Changed(v => v with { MaxSwingDuration = TimeSpan.Zero }),
            "maxSwingDuration"),
        new(
            "min swing above max swing",
            () => Changed(v => v with { MinSwingDuration = TimeSpan.FromSeconds(0.9) }),
            "minSwingDuration"),
        new("no leg in the air", () => Changed(v => v with { MaxLegsInAir = 0 }), "maxLegsInAir"),
        new("four legs in the air", () => Changed(v => v with { MaxLegsInAir = 4 }), "maxLegsInAir"),
        new("zero stability margin", () => Changed(v => v with { StabilityMargin = Length.Zero }), "stabilityMargin"),
        new(
            "zero soft region margin",
            () => Changed(v => v with { SoftRegionMargin = Length.Zero }),
            "softRegionMargin"),
        new(
            "zero linear acceleration",
            () => Changed(v => v with { AverageLinearAcceleration = Acceleration.Zero }),
            "averageLinearAcceleration"),
        new(
            "zero angular acceleration",
            () => Changed(v => v with { AverageAngularAcceleration = RotationalAcceleration.Zero }),
            "averageAngularAcceleration"),
        new(
            "zero min ramp duration",
            () => Changed(v => v with { MinRampDuration = TimeSpan.Zero }),
            "minRampDuration"),
        new("zero max speed", () => Changed(v => v with { MaxSpeed = Speed.Zero }), "maxSpeed"),
        new(
            "zero max turn rate",
            () => Changed(v => v with { MaxTurnRate = RotationalSpeed.Zero }),
            "maxTurnRate"),
        new("zero lean shift rate", () => Changed(v => v with { LeanShiftRate = Speed.Zero }), "leanShiftRate"),
        new(
            "zero lean rotation rate",
            () => Changed(v => v with { LeanRotationRate = RotationalSpeed.Zero }),
            "leanRotationRate"),
        new(
            "zero joint speed headroom",
            () => Changed(v => v with { JointSpeedHeadroom = Ratio.Zero }),
            "jointSpeedHeadroom"),
        new(
            "joint speed headroom above 100%",
            () => Changed(v => v with { JointSpeedHeadroom = Ratio.FromPercent(101) }),
            "jointSpeedHeadroom"),
    ];

    [Theory]
    [MemberData(nameof(DataFor_GivenInvalidValue_WhenCreate_ThenThrows))]
    public void GivenInvalidValue_WhenCreate_ThenThrows(InvalidInput input)
    {
        // Given
        var create = input.Create;

        // When
        var exception = Record.Exception(create);

        // Then
        var outOfRange = Assert.IsType<ArgumentOutOfRangeException>(exception);
        Assert.Equal(input.ParamNameExpected, outOfRange.ParamName);
    }

    static WalkingParameters Changed(Func<Values, Values> change) => change(Values.Default).Create();

    // The default parameters as plain values, so a row can change one with `with` and then build them through the
    // validating constructor.
    record Values(
        (Length Min, Length Max) StanceWidthRange,
        Length LowBodyHeight,
        Length LowStanceWidth,
        Length LowWalkingHeight,
        Length LiftHeight,
        Speed VHalf,
        Length MinimumStep,
        Length MaxStepLength,
        Length SettleTolerance,
        double SwingToDriftRatio,
        Speed SettleSpeed,
        TimeSpan MinSwingDuration,
        TimeSpan MaxSwingDuration,
        int MaxLegsInAir,
        Length StabilityMargin,
        Length SoftRegionMargin,
        Acceleration AverageLinearAcceleration,
        RotationalAcceleration AverageAngularAcceleration,
        TimeSpan MinRampDuration,
        Speed MaxSpeed,
        RotationalSpeed MaxTurnRate,
        Speed LeanShiftRate,
        RotationalSpeed LeanRotationRate,
        Ratio JointSpeedHeadroom)
    {
        public static Values Default => new(
            D.StanceWidthRange, D.LowBodyHeight, D.LowStanceWidth, D.LowWalkingHeight, D.LiftHeight, D.VHalf, D.MinimumStep, D.MaxStepLength, D.SettleTolerance, D.SwingToDriftRatio,
            D.SettleSpeed, D.MinSwingDuration, D.MaxSwingDuration, D.MaxLegsInAir, D.StabilityMargin,
            D.SoftRegionMargin, D.AverageLinearAcceleration, D.AverageAngularAcceleration, D.MinRampDuration,
            D.MaxSpeed, D.MaxTurnRate, D.LeanShiftRate, D.LeanRotationRate, D.JointSpeedHeadroom);

        public WalkingParameters Create() => new(
            StanceWidthRange, LowBodyHeight, LowStanceWidth, LowWalkingHeight, LiftHeight, VHalf, MinimumStep, MaxStepLength, SettleTolerance, SwingToDriftRatio, SettleSpeed,
            MinSwingDuration, MaxSwingDuration, MaxLegsInAir, StabilityMargin, D.CenterOfMassOffset, SoftRegionMargin,
            AverageLinearAcceleration, AverageAngularAcceleration, MinRampDuration, MaxSpeed, MaxTurnRate, LeanShiftRate,
            LeanRotationRate, JointSpeedHeadroom);
    }
}
