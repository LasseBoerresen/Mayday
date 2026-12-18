using JetBrains.Annotations;
using Mayday.Domain.MotionPlanning;
using Mayday.Domain.MotionPlanning.Internal.Gait;
using TestSupport;
using UnitsNet;
using Xunit;

namespace MaydayTests.Unit.Domain.MotionPlanning.Internal.Gait;

[TestSubject(typeof(StepLength))]
public class StepLengthTests
{
    public record TestInput(TestId Id, double DriftSpeedCmPerS, double LongestStepCm, double StepExpectedCm)
    {
        public override string ToString() => Id;
    }

    // Default parameters: VHalf 3 cm/s, MinimumStep 2 cm.
    public static TheoryData<TestInput> DataFor_GivenDriftSpeed_WhenFor_ThenFollowsTheCurveBetweenMinimumAndLongest() =>
    [
        new(Id: "no drift: no step", DriftSpeedCmPerS: 0, LongestStepCm: 8, StepExpectedCm: 0),
        new(Id: "VHalf: half the longest step", DriftSpeedCmPerS: 3, LongestStepCm: 8, StepExpectedCm: 4),
        new(Id: "on the curve", DriftSpeedCmPerS: 5, LongestStepCm: 8, StepExpectedCm: 5),
        new(Id: "slow drift: the minimum step", DriftSpeedCmPerS: 0.5, LongestStepCm: 8, StepExpectedCm: 2),
        new(Id: "little room: at most the longest step", DriftSpeedCmPerS: 0.5, LongestStepCm: 1.5, StepExpectedCm: 1.5),
    ];

    [Theory]
    [MemberData(nameof(DataFor_GivenDriftSpeed_WhenFor_ThenFollowsTheCurveBetweenMinimumAndLongest))]
    public void GivenDriftSpeed_WhenFor_ThenFollowsTheCurveBetweenMinimumAndLongest(TestInput input)
    {
        // Given
        var driftSpeed = Speed.FromCentimetersPerSecond(input.DriftSpeedCmPerS);

        // When
        var step = StepLength.For(driftSpeed, Length.FromCentimeters(input.LongestStepCm), WalkingParameters.Default);

        // Then
        Assert.Equal(input.StepExpectedCm, step.Centimeters, 1e-9);
    }
}
