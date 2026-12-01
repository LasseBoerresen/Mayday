using JetBrains.Annotations;
using Mayday.Domain;
using Mayday.Domain.Internal;
using Moq;
using RobotDomain.Geometry;
using Xunit;

namespace MaydayTests.Unit.Domain;

[TestSubject(typeof(MirroredInYLegPostureByPositionMap))]
public class MirroredInYLegPostureByPositionMapTests
{
    [Fact]
    public void GivenMap_WhenGetForTipPosition_ThenReturnsMapsPostureForPositionMirroredInY()
    {
        // Given
        var currentPosture = MaydayLegPosture.SittingTall;
        var postureForMirroredPosition = MaydayLegPosture.Neutral;

        Mock<LegPostureByPositionMap> mapMock = new();
        mapMock
            .Setup(m => m.GetFor(new Xyz(0.2, -0.05, -0.1), currentPosture))
            .Returns(postureForMirroredPosition);

        MirroredInYLegPostureByPositionMap mirroredMap = new(mapMock.Object);

        // When
        var posture = mirroredMap.GetFor(new Xyz(0.2, 0.05, -0.1), currentPosture);

        // Then
        Assert.Equal(postureForMirroredPosition, posture);
    }

    [Fact]
    public void GivenMapCoveringAPosition_WhenCoversItsMirrorInY_ThenTrue()
    {
        // Given
        Mock<LegPostureByPositionMap> mapMock = new();
        mapMock
            .Setup(m => m.Covers(new Xyz(0.2, -0.05, -0.1)))
            .Returns(true);

        MirroredInYLegPostureByPositionMap mirroredMap = new(mapMock.Object);

        // When
        var covered = mirroredMap.Covers(new Xyz(0.2, 0.05, -0.1));

        // Then
        // An unmirrored lookup would hit the mock's default, false.
        Assert.True(covered);
    }
}
