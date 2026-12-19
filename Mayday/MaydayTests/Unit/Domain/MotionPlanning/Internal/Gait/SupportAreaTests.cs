using JetBrains.Annotations;
using Mayday.Domain.MotionPlanning.Internal.Gait;
using RobotDomain.Geometry;
using TestSupport;
using Xunit;

namespace MaydayTests.Unit.Domain.MotionPlanning.Internal.Gait;

[TestSubject(typeof(SupportArea))]
public class SupportAreaTests
{
    public record TestInput(TestId Id, (double X, double Y)[] FeetCm, (double X, double Y) PointCm, double DistanceExpectedCm)
    {
        public override string ToString() => Id;
    }

    // A square 20 cm on a side around the origin, its corners listed in no particular order, with one foot inside it.
    static readonly (double X, double Y)[] Square = [(10, 10), (-10, -10), (10, -10), (0, 2), (-10, 10)];

    public static TheoryData<TestInput> DataFor_GivenFeet_WhenSignedDistance_ThenIsPositiveInsideAndNegativeOutside() =>
    [
        new("square: the centre", Square, (0, 0), 10),
        new("square: nearer one edge", Square, (7, -1), 3),
        new("square: on an edge", Square, (10, 4), 0),
        new("square: outside an edge", Square, (15, 0), -5),
        new("square: outside a corner", Square, (13, 14), -5),
        new("two feet: on the segment between them", [(0, -10), (0, 10)], (0, 3), 0),
        new("two feet: beside the segment", [(0, -10), (0, 10)], (2, 0), -2),
        new("two feet: past an end", [(0, -10), (0, 10)], (0, 13), -3),
        new("collinear feet: beside the line", [(-10, 0), (0, 0), (10, 0)], (0, -4), -4),
        new("one foot", [(3, 0)], (0, 4), -5),
        new("the same foot twice", [(3, 0), (3, 0)], (0, 4), -5),
    ];

    [Theory]
    [MemberData(nameof(DataFor_GivenFeet_WhenSignedDistance_ThenIsPositiveInsideAndNegativeOutside))]
    public void GivenFeet_WhenSignedDistance_ThenIsPositiveInsideAndNegativeOutside(TestInput input)
    {
        // Given
        var area = SupportArea.Of(input.FeetCm.Select(f => new Xyz(f.X / 100, f.Y / 100, -0.1)));

        // When
        var distance = area.SignedDistance(new Xyz(input.PointCm.X / 100, input.PointCm.Y / 100, 0.2));

        // Then
        Assert.Equal(input.DistanceExpectedCm, distance.Centimeters, 1e-9);
    }

    [Fact]
    public void GivenNoFeet_WhenSignedDistance_ThenIsNegativeInfinity()
    {
        // Given
        var area = SupportArea.Of([]);

        // When
        var distance = area.SignedDistance(Xyz.Zero);

        // Then
        Assert.Equal(double.NegativeInfinity, distance.Meters);
    }
}
