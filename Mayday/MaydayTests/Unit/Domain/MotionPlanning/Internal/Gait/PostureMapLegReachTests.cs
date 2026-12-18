using JetBrains.Annotations;
using Mayday.Domain;
using Mayday.Domain.MotionPlanning.Internal.Gait;
using Moq;
using RobotDomain.Geometry;
using Xunit;

namespace MaydayTests.Unit.Domain.MotionPlanning.Internal.Gait;

[TestSubject(typeof(PostureMapLegReach))]
public class PostureMapLegReachTests
{
    static readonly Xyz Tip = new(0.15, 0.04, -0.08);
    static readonly Xyz MirroredTip = new(0.15, -0.04, -0.08);
    static readonly MaydayLegPosture Folded = MaydayLegPosture.FromRevolutions(0.02, -0.3, -0.1);
    static readonly MaydayLegPosture Upright = MaydayLegPosture.FromRevolutions(0.02, -0.2, -0.25);

    [Fact]
    public void GivenLeftLegMap_WhenPostureForARightLegsTip_ThenIsTheMapsPostureForTheMirroredTip()
    {
        // Given
        Mock<LegPostureByPositionMap> leftLegMap = new();
        leftLegMap.Setup(m => m.GetFor(MirroredTip, MaydayLegPosture.Standing)).Returns(Upright);
        leftLegMap.Setup(m => m.Covers(MirroredTip)).Returns(true);
        var reach = new PostureMapLegReach(leftLegMap.Object);

        // When
        var posture = reach.PostureFor(MaydayLegId.RightCenter, Tip, MaydayLegPosture.Standing);

        // Then
        Assert.Equal(Upright, posture);
        Assert.True(reach.Covers(MaydayLegId.RightCenter, Tip));
        Assert.False(reach.Covers(MaydayLegId.LeftCenter, Tip));
        Assert.Same(leftLegMap.Object, reach.LeftLegMap);
    }

    [Fact]
    public void GivenMapWithAFoldedAndAnUprightConfiguration_WhenPostureForFromAFoldedStart_ThenIsTheUprightOne()
    {
        // Given
        Mock<LegPostureByPositionMap> leftLegMap = new();
        leftLegMap.Setup(m => m.GetFor(Tip, Folded)).Returns(Folded);
        leftLegMap.Setup(m => m.GetFor(Tip, MaydayLegPosture.Standing)).Returns(Upright);
        var reach = new PostureMapLegReach(leftLegMap.Object);

        // When
        var posture = reach.PostureFor(MaydayLegId.LeftBack, Tip, Folded);

        // Then
        Assert.Equal(Upright, posture);
    }

    [Fact]
    public void GivenMapWithAnUprightConfiguration_WhenPostureFor_ThenIsTheOneClosestToTheStart()
    {
        // Given
        var start = MaydayLegPosture.FromRevolutions(0.0, -0.22, -0.2);
        Mock<LegPostureByPositionMap> leftLegMap = new(MockBehavior.Strict);
        leftLegMap.Setup(m => m.GetFor(Tip, start)).Returns(Upright);
        var reach = new PostureMapLegReach(leftLegMap.Object);

        // When
        var posture = reach.PostureFor(MaydayLegId.LeftFront, Tip, start);

        // Then
        Assert.Equal(Upright, posture);
    }
}
