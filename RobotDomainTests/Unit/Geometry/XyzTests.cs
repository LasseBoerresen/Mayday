using JetBrains.Annotations;
using RobotDomain.Geometry;
using UnitsNet;
using Xunit;

namespace RobotDomainTests.Unit.Geometry;

[TestSubject(typeof(Xyz))]
public class XyzTests
{
    [Theory]
    [InlineData(10, 0, 0)]
    [InlineData(0, -250, 0)]
    [InlineData(0, 0, 1000)]
    public void GivenCoordinatesBeyondTheRobotsReach_WhenCreate_ThenKeepsTheCoordinates(double x, double y, double z)
    {
        // When
        var xyz = new Xyz(x, y, z);

        // Then
        Assert.Equal(Length.FromMeters(x), xyz.X);
        Assert.Equal(Length.FromMeters(y), xyz.Y);
        Assert.Equal(Length.FromMeters(z), xyz.Z);
    }

    [Fact]
    public void GivenNaNCoordinate_WhenCreate_ThenThrowsArgumentException()
    {
        Assert.Throws<ArgumentException>(() => new Xyz(double.NaN, 0, 0));
    }

    [Theory]
    [InlineData(0.5, 0.25, 1, 0.5)]
    [InlineData(-1, 0, 1, 0)]
    [InlineData(2, 0, 1, 1)]
    [InlineData(0.5, 0, 0, 0)]
    public void GivenAPointBesideASegmentFromTheOrigin_WhenGetFractionOfProgressBetween_ThenIsWhereItsNearestPointLies(
        double pointX, double pointY, double endX, double fractionExpected)
    {
        // When
        var fraction = new Xyz(pointX, pointY, 0).GetFractionOfProgressBetween(Xyz.Zero, new Xyz(endX, 0, 0));

        // Then
        Assert.Equal(fractionExpected, fraction.DecimalFractions, 1e-6);
    }
}
