using System.Numerics;
using JetBrains.Annotations;
using RobotDomain.Geometry;
using TestSupport;
using UnitsNet;
using Xunit;

namespace RobotDomainTests.Unit.Geometry;

[TestSubject(typeof(Triangle3D))]
public class Triangle3DTests
{
    // A right triangle in the ground plane with 10 cm legs along x and y.
    static readonly Triangle3D Triangle = new(new Xyz(0, 0, 0), new Xyz(0.1, 0, 0), new Xyz(0, 0.1, 0));

    static readonly Length Tolerance = Length.FromMillimeters(0.01);

    [Fact]
    public void GivenRightTriangle_WhenArea_ThenIsHalfTheProductOfItsLegs()
    {
        // When
        var area = Triangle.Area();

        // Then
        Assert.Equal(50, area.SquareCentimeters, precision: 3);
    }

    [Fact]
    public void GivenTriangle_WhenCenter_ThenIsTheMeanOfItsVertices()
    {
        // When
        var center = Triangle.Center();

        // Then
        TestObjectFactory.AssertXyzEqual("center", new Xyz(0.1 / 3, 0.1 / 3, 0), center, Tolerance);
    }

    [Fact]
    public void GivenRayThroughTheTriangle_WhenLookForIntersectionWith_ThenReturnsTheHitAndItsDistance()
    {
        // Given
        Ray3D ray = new(Origin: new Xyz(0.02, 0.03, 1), Direction: new Xyz(0, 0, -1));

        // When
        var intersection = Triangle.LookForIntersectionWith(ray);

        // Then
        Assert.NotNull(intersection);
        TestObjectFactory.AssertXyzEqual("hit", new Xyz(0.02, 0.03, 0), intersection.Value.Point, Tolerance);
        Assert.Equal(1, intersection.Value.Distance.Meters, precision: 5);
    }

    public record TestInput(TestId Id, Xyz Origin);

    public static TheoryData<TestInput> RaysBesideTheTriangle =>
    [
        new(Id: "beyond the hypotenuse", Origin: new Xyz(0.08, 0.08, 1)),
        new(Id: "beside the x leg", Origin: new Xyz(0.05, -0.05, 1)),
        new(Id: "beside the y leg", Origin: new Xyz(-0.05, 0.05, 1)),
    ];

    [Theory]
    [MemberData(nameof(RaysBesideTheTriangle))]
    public void GivenRayBesideTheTriangle_WhenLookForIntersectionWith_ThenReturnsNull(TestInput input)
    {
        // Given
        Ray3D ray = new(Origin: input.Origin, Direction: new Xyz(0, 0, -1));

        // When
        var intersection = Triangle.LookForIntersectionWith(ray);

        // Then
        Assert.Null(intersection);
    }

    [Fact]
    public void GivenThreeVertices_WhenFromList_ThenIsTheTriangleOfThem()
    {
        // When
        var triangle = Triangle3D.FromList([Triangle.v0, Triangle.v1, Triangle.v2]);

        // Then
        Assert.Equal(Triangle, triangle);
    }

    [Fact]
    public void GivenTwoVertices_WhenFromList_ThenThrowsArgumentException()
    {
        Assert.Throws<ArgumentException>(() => Triangle3D.FromList([Triangle.v0, Triangle.v1]));
    }

    [Fact]
    public void GivenTriangleInTheGroundPlane_WhenToPlane_ThenIsTheGroundPlane()
    {
        // When
        var plane = Triangle.ToPlane();

        // Then
        Assert.Equal(1, Math.Abs(plane.Normal.Z), precision: 5);
        Assert.Equal(0, plane.D, precision: 5);
        Assert.Equal(0, Plane.DotCoordinate(plane, new Vector3(0.3f, -0.7f, 0)), precision: 5);
    }
}
