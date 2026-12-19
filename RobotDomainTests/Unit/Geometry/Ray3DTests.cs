using System.Numerics;
using JetBrains.Annotations;
using RobotDomain.Geometry;
using Xunit;

namespace RobotDomainTests.Unit.Geometry;

[TestSubject(typeof(Ray3D))]
public class Ray3DTests
{
    [Fact]
    public void GivenUnitRayPointingAtAPlane_WhenDistanceToPlane_ThenIsHowFarAlongTheRayItLies()
    {
        // Given
        Ray3D ray = new(Origin: new Xyz(0.1, -0.2, 0.5), Direction: new Xyz(0, 0, -1));
        var groundPlane = new Plane(Vector3.UnitZ, 0);

        // When
        var distance = ray.DistanceToPlane(groundPlane);

        // Then
        Assert.Equal(50, distance.Centimeters, precision: 3);
    }
}
