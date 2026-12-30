using JetBrains.Annotations;
using Mayday.Domain;
using Mayday.Domain.MotionPlanning.Internal.Gait;
using RobotDomain.Geometry;
using TestSupport;
using Xunit;

namespace MaydayTests.Unit.Domain.MotionPlanning.Internal.Gait;

[TestSubject(typeof(LegClearance))]
public class LegClearanceTests
{
    public record DistanceInput(TestId Id, Xyz FrontFoot, Xyz CentreFoot, Transform Lean, double DistanceExpected)
    {
        public override string ToString() => Id;
    }

    // The left front leg is mounted at (0.085, 0.075) and the left centre leg at (0, 0.1) in the thorax frame.
    public static TheoryData<DistanceInput> DataFor_GivenTwoLegs_WhenBetween_ThenIsTheLeastDistanceBetweenTheirLines() =>
    [
        new("straight out, side by side", new Xyz(0.085, 0.3, 0), new Xyz(0, 0.3, 0), Transform.Zero, 0.085),
        new("the height of a foot does not count", new Xyz(0.085, 0.3, 0.05), new Xyz(0, 0.3, 0), Transform.Zero, 0.085),
        new("a foot beside the other leg", new Xyz(0.085, 0.3, 0), new Xyz(0.065, 0.2, 0), Transform.Zero, 0.02),
        new("crossing", new Xyz(0, 0.25, 0), new Xyz(0.085, 0.25, 0), Transform.Zero, 0),
        new("the mounts move with the lean", new Xyz(0.185, 0.3, 0), new Xyz(0.1, 0.3, 0),
            Transform.FromXyz(new Xyz(0.1, 0, 0.1)), 0.085),
    ];

    [Theory]
    [MemberData(nameof(DataFor_GivenTwoLegs_WhenBetween_ThenIsTheLeastDistanceBetweenTheirLines))]
    public void GivenTwoLegs_WhenBetween_ThenIsTheLeastDistanceBetweenTheirLines(DistanceInput input)
    {
        // Given
        var (front, centre) = (MaydayLegId.LeftFront, MaydayLegId.LeftCenter);

        // When
        var distance = LegClearance.Between(front, input.FrontFoot, centre, input.CentreFoot, input.Lean);
        var swapped = LegClearance.Between(centre, input.CentreFoot, front, input.FrontFoot, input.Lean);

        // Then
        Assert.Equal(input.DistanceExpected, distance.Meters, 1e-6);
        Assert.Equal(distance, swapped);
    }
}
