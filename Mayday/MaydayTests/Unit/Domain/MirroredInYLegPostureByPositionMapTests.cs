using JetBrains.Annotations;
using Mayday.Domain;
using Moq;
using RobotDomain.Geometry;
using TestSupport;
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

    public static TheoryData<TestInput> DataFor_GivenLeftLegMap_WhenForLeg_ThenLeftLegsGetItAndRightLegsItsMirror() =>
    [
        new(Id: "0", LegId: MaydayLegId.LeftFront, IsMirrored: false),
        new(Id: "1", LegId: MaydayLegId.LeftCenter, IsMirrored: false),
        new(Id: "2", LegId: MaydayLegId.LeftBack, IsMirrored: false),
        new(Id: "3", LegId: MaydayLegId.RightFront, IsMirrored: true),
        new(Id: "4", LegId: MaydayLegId.RightCenter, IsMirrored: true),
        new(Id: "5", LegId: MaydayLegId.RightBack, IsMirrored: true),
    ];

    [Theory]
    [MemberData(nameof(DataFor_GivenLeftLegMap_WhenForLeg_ThenLeftLegsGetItAndRightLegsItsMirror))]
    public void GivenLeftLegMap_WhenForLeg_ThenLeftLegsGetItAndRightLegsItsMirror(TestInput input)
    {
        // Given
        Mock<LegPostureByPositionMap> leftLegMapMock = new();
        leftLegMapMock
            .Setup(m => m.Covers(new Xyz(0.2, -0.05, -0.1)))
            .Returns(true);

        // When
        var map = MirroredInYLegPostureByPositionMap.ForLeg(input.LegId, leftLegMapMock.Object);

        // Then
        if (input.IsMirrored)
            Assert.True(map.Covers(new Xyz(0.2, 0.05, -0.1)));
        else
            Assert.Same(leftLegMapMock.Object, map);
    }

    public record TestInput(TestId Id, MaydayLegId LegId, bool IsMirrored)
    {
        public override string ToString() => $"{Id}: {LegId}";
    }
}
