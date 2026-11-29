using System.Text.Json;
using Mayday.DataAccess;
using Mayday.Domain;
using RobotDomain.Geometry;
using RobotDomain.Structures;
using RobotDomain.Time;
using UnitsNet;
using Xunit;
using Xunit.Abstractions;
using static TestSupport.TestObjectFactory;
using TestSupport;
using MaydayTestObjectMother = MaydayTests.Integration.Domain.Base.TestObjectMother;

namespace MaydayTests.Integration.Domain;

public class MaydayLegInverseKinematicsTests
{
    readonly MaydayLeg _leg = MaydayTestObjectMother.CreateEchoLegWithDefaultMap(new(Side.Left, SidePosition.Center));

    [Fact]
    public void WhenSetReachableTipPositionTo_TheReachesThatPosition()
    {
        var testId = nameof(WhenSetReachableTipPositionTo_TheReachesThatPosition);
    
        // When
        var expectedTipPosition = Xyz.Zero with { X = Length.FromMeters(0.2) };
        var expectedTipPositionTimed = Timed<Xyz>.Passed(expectedTipPosition);
        
        _leg.SetTipPositionTo(expectedTipPositionTimed);
        
        // Then
        var actualTipPosition = _leg.GetTransformOf(LinkName.Tip).Xyz;
        
        AssertXyzEqual(testId, expectedTipPosition, actualTipPosition);
    }
}
