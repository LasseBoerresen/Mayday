using System.Numerics;
using JetBrains.Annotations;
using TestSupport;
using RobotDomain.Geometry;
using UnitsNet;
using Xunit;
using Xunit.Abstractions;
using static TestSupport.TestObjectFactory;

namespace RobotDomainTests.Unit.Geometry;

[TestSubject(typeof(Transform))]
public class TransformTests
{
    readonly ITestOutputHelper _testOutputHelper;

    public TransformTests(ITestOutputHelper testOutputHelper)
    {
        _testOutputHelper = testOutputHelper;
    }

    public static TheoryData<string, Transform, Transform, Transform>
        DataFor_GivenTwoTransforms__WhenAdd__ThenReturnsExpectedTransform()
    {
        return new()
        {
            {"0", Transform.Zero, Transform.Zero, Transform.Zero},
            {"1", Transform.FromXyz(new(0.1, 0, 0)), Transform.Zero, Transform.FromXyz(new(0.1, 0, 0))},
            {"2", Transform.FromXyz(new(0.1, 0, 0)), Transform.FromXyz(new(0.1, 0, 0)), Transform.FromXyz(new(0.2, 0, 0))},
            {
                "3, quarter yaw: 1x -> 1y", 
                Transform.FromQ(Q.FromRpy(new(0, 0, 0.25))), 
                Transform.FromXyz(new(1, 0, 0)), 
                new Transform(new(0, 1, 0), Q.FromRpy(new(0, 0, 0.25)))},
        };
    }

    [Theory]
    [MemberData(nameof(DataFor_GivenTwoTransforms__WhenAdd__ThenReturnsExpectedTransform))]
    void GivenTwoTransforms__WhenAdd__ThenReturnsExpectedTransform(string testId, Transform a, Transform b, Transform expected)
    {
        // When
        var actual = a + b;
        
        // Then
        AssertTransformEqual(testId, expected, actual);
    }
    
    public static TheoryData<string, Transform, Transform, Transform, Transform>
        DataFor_GivenThreeTransforms__WhenAddAndAdd__ThenReturnsExpectedTransform()
    {
        return new()
        {
            {"0", Transform.Zero, Transform.Zero, Transform.Zero, Transform.Zero},
            {"1", Transform.FromXyz(new(1, 0, 0)), Transform.Zero, Transform.Zero, Transform.FromXyz(new(1, 0, 0))},
            {"2", Transform.FromXyz(new(0.1, 0, 0)), Transform.FromXyz(new(0.1, 0, 0)), Transform.FromXyz(new(0.1, 0, 0)), Transform.FromXyz(new(0.3, 0, 0))},
            {
                "3, quarter yaw, 1x:  1y -> ", 
                new Transform(new(0.1, 0, 0), Q.FromRpy(new(0, 0, 0.25))), 
                new Transform(new(0.2, 0, 0), Q.FromRpy(new(0, 0, 0.25))),
                new Transform(new(0.3, 0, 0), Q.FromRpy(new(0, 0, 0.25))),
                new Transform(new(-0.2, 0.2, 0), Q.FromRpy(new(0, 0, 0.75)))},
        };
    }

    [Theory]
    [MemberData(nameof(DataFor_GivenThreeTransforms__WhenAddAndAdd__ThenReturnsExpectedTransform))]
    void GivenThreeTransforms__WhenAddAndAdd__ThenReturnsExpectedTransform(
        string testId, Transform a, Transform b, Transform c, Transform expected)
    {
        // When
        var actual = a + b + c;
        
        // Then
        AssertTransformEqual(testId, expected, actual);
    }

    [Fact]
    public void GivenNonZeroTransform__WhenCalculateHalfwayToZero__ThenShouldBeHalfway()
    {
        // Given
        // Q.FromAxisAngle requires a unit axis; an unnormalized one yields a non-unit quaternion.
        var axis = Vector3.Normalize(new(1, 0, 1));
        var transformGiven = new Transform(
            new Xyz(0.2, 0.4, -0.6),
            Q.FromAxisAngle(axis, Angle.FromRevolutions(0.2)));
        
        // When
        var actualHalfwayTransform =  transformGiven.HalfWayTo(Transform.Zero);
        
        // Then
        var transformExpected = new Transform(
            new Xyz(0.1, 0.2, -0.3), 
            Q.FromAxisAngle(axis, Angle.FromRevolutions(0.1)));
        
        AssertTransformEqual("testIdFoo", transformExpected, actualHalfwayTransform);
    }

    [Fact]
    public void GivenRotationWithNegativeW_WhenHalfwayToZero_ThenHalvesTheShorterRotation()
    {
        // Given
        // 0.1 rev about +x, stored with W < 0.
        var transformGiven = Transform.FromQ(-Q.FromAxisAngle(Vector3.UnitX, Angle.FromRevolutions(0.1)));

        // When
        var actualHalfwayTransform = transformGiven.HalfWayTo(Transform.Zero);

        // Then
        // Compared with Q's own tolerance: Transform.IsAlmostEqual accepts large rotation differences (MAY-91).
        var expected = Q.FromAxisAngle(Vector3.UnitX, Angle.FromRevolutions(0.05));
        Assert.True(
            actualHalfwayTransform.Q.IsOrientationAlmostEqual(expected),
            TestMessage("halfway", expected, actualHalfwayTransform.Q));
    }
}
