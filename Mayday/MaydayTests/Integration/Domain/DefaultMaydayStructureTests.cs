using RobotDomain.Geometry;
using RobotDomain.Structures;
using RobotDomain.Time;
using Mayday.Domain;
using Mayday.Domain.Components;
using TestSupport;
using UnitsNet;
using Xunit;
using MaydayTestObjectMother = MaydayTests.Integration.Domain.Base.TestObjectMother;

namespace MaydayTests.Integration.Domain;

/// <summary>
/// <see cref="DefaultMaydayStructure"/> with echo joints and the posture map the robot uses.
/// </summary>
public class DefaultMaydayStructureTests
{
    public static TheoryData<TestInput> DataFor_GivenSittingTall_WhenMoveAllTipsForward5cm_ThenTipMoves5cmForward()
    {
        return new()
        {
            new(Id: "LeftFront", MaydayLegId: MaydayLegId.LeftFront),
            new(Id: "LeftCenter", MaydayLegId: MaydayLegId.LeftCenter),
            new(Id: "LeftBack", MaydayLegId: MaydayLegId.LeftBack),
            new(Id: "RightFront", MaydayLegId: MaydayLegId.RightFront),
            new(Id: "RightCenter", MaydayLegId: MaydayLegId.RightCenter),
            new(Id: "RightBack", MaydayLegId: MaydayLegId.RightBack),
        };
    }

    /// <summary>
    /// The echo prediction of <see cref="MaydayStructureManualTests.GivenSittingTallRobot_WhenMoveAllTipsForward5cm_ThenAllTipsMoveForward"/>.
    /// </summary>
    [Theory]
    [MemberData(nameof(DataFor_GivenSittingTall_WhenMoveAllTipsForward5cm_ThenTipMoves5cmForward))]
    public void GivenSittingTall_WhenMoveAllTipsForward5cm_ThenTipMoves5cmForward(TestInput input)
    {
        // Given
        var mayStructure = MaydayTestObjectMother.CreateEchoStructureWithDefaultMap();
        mayStructure.SetPostureForAllLegs(Timed<MaydayLegPosture>.Passed(MaydayLegPosture.SittingTall));
        var tipPositionBefore = mayStructure.GetPositionsOf(LinkName.Tip).ToLegDict()[input.MaydayLegId];

        // When
        var forward5Cm = Xyz.Zero with { X = Length.FromCentimeters(5) };
        mayStructure.MoveTipsBy(Timed<Xyz>.Passed(forward5Cm));

        // Then
        var tipPositionAfter = mayStructure.GetPositionsOf(LinkName.Tip).ToLegDict()[input.MaydayLegId];

        // The posture map places tips only to about 1 cm (MAY-74), which the default tolerance allows.
        TestObjectFactory.AssertXyzEqual(input.Id.Value, forward5Cm, tipPositionAfter - tipPositionBefore);
    }

    public static TheoryData<string, LinkName, Transform>
        DataFor_GivenNeutral_WhenGetTransformsOf_ThenLeftFrontIsLegFrameTransformAtItsMount()
    {
        return TestObjectFactory.DataFor_GivenLegWithJointsAtZero_WhenGetLinkTransform_ThenReturnsExpected();
    }

    /// <summary>
    /// The echo prediction of <see cref="MaydayTests.Integration.MaydayLegTests"/>'s link transform test: the structure reports
    /// body-frame transforms, which for a leg are its mount on the thorax followed by the leg-frame transform.
    /// </summary>
    [Theory]
    [MemberData(nameof(DataFor_GivenNeutral_WhenGetTransformsOf_ThenLeftFrontIsLegFrameTransformAtItsMount))]
    public void GivenNeutral_WhenGetTransformsOf_ThenLeftFrontIsLegFrameTransformAtItsMount(
        string testId, LinkName linkName, Transform expectedInLegFrame)
    {
        // Given
        var mayStructure = MaydayStructureFactory.CreateEcho();
        mayStructure.SetPostureForAllLegs(Timed<MaydayLegPosture>.Passed(MaydayLegPosture.Neutral));

        // When
        var actualTransform = mayStructure.GetTransformsOf(linkName).LF;

        // Then
        var expectedInBodyFrame = Thorax.LeftFrontTransform + expectedInLegFrame;
        TestObjectFactory.AssertTransformEqual(testId, expectedInBodyFrame, actualTransform);
    }

    public record TestInput(TestId Id, MaydayLegId MaydayLegId);
}
