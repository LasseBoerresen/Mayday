using JetBrains.Annotations;
using Mayday.Domain;
using Mayday.Domain.MotionPlanning;
using RobotDomain.Geometry;
using RobotDomain.Structures;
using RobotDomain.Time;
using TestSupport;
using Xunit;
using Length = UnitsNet.Length;
using MaydayTestObjectMother = MaydayTests.Integration.Domain.Base.TestObjectMother;

namespace MaydayTests.Integration.Domain.MotionPlanning;

[TestSubject(typeof(DefaultMaydayDirectMotionCommander))]
public class DefaultMaydayDirectMotionCommanderTests
{
    [Fact]
    public void GivenEchoStructure_WhenSetOnePostureForAllLegs_ThenEveryLegTakesIt()
    {
        // Given
        var structure = MaydayTestObjectMother.CreateEchoStructureWithDefaultMap();
        var commander = new DefaultMaydayDirectMotionCommander(structure);

        // When
        commander.SetPosture(Timed<MaydayLegPosture>.Passed(MaydayLegPosture.StandingWide));

        // Then
        Assert.All(structure.GetPostures(), posture => Assert.Equal(MaydayLegPosture.StandingWide, posture));
    }

    [Fact]
    public void GivenEchoStructure_WhenSetAPosturePerLeg_ThenEachLegTakesItsOwn()
    {
        // Given
        var structure = MaydayTestObjectMother.CreateEchoStructureWithDefaultMap();
        var commander = new DefaultMaydayDirectMotionCommander(structure);
        var postures = new MaydayStructurePosture(
            RF: MaydayLegPosture.Standing,
            RC: MaydayLegPosture.StandingWide,
            RB: MaydayLegPosture.StandingHigh,
            LF: MaydayLegPosture.Sitting,
            LC: MaydayLegPosture.SittingTall,
            LB: MaydayLegPosture.Neutral);

        // When
        commander.SetPosture(Timed<MaydayStructurePosture>.Passed(postures));

        // Then
        Assert.Equal(postures.ToSet(), structure.GetPostures());
    }

    [Fact]
    public void GivenTipPositionsOfAnotherPosture_WhenSetTipPositionsForLegs_ThenEveryTipMovesThere()
    {
        // Given
        var structure = MaydayTestObjectMother.CreateEchoStructureWithDefaultMap();
        var commander = new DefaultMaydayDirectMotionCommander(structure);
        structure.SetPostureForAllLegs(Timed<MaydayLegPosture>.Passed(MaydayLegPosture.StandingWide));
        var tipPositions = structure.GetPositionsOf(LinkName.Tip);
        structure.SetPostureForAllLegs(Timed<MaydayLegPosture>.Passed(MaydayLegPosture.Standing));

        // When
        commander.SetTipPositionsForLegs(Timed<MaydayStructureSet<Xyz>>.Passed(tipPositions));

        // Then
        var actual = structure.GetPositionsOf(LinkName.Tip);
        foreach (var (expectedTip, actualTip) in tipPositions.Zip(actual))
            TestObjectFactory.AssertXyzEqual("tip", expectedTip, actualTip, Length.FromCentimeters(1));
    }

    [Fact]
    public void GivenEchoStructure_WhenMoveTipPositions_ThenThrowsNotSupported()
    {
        // Given
        var commander = new DefaultMaydayDirectMotionCommander(
            MaydayTestObjectMother.CreateEchoStructureWithDefaultMap());
        var tipDeltas = MaydayStructureSet<Xyz>.FromSingle(new Xyz(0.01, 0, 0));

        // When
        void MoveTips() => commander.MoveTipPositions(Timed<MaydayStructureSet<Xyz>>.Passed(tipDeltas));

        // Then
        Assert.Throws<NotSupportedException>(MoveTips);
    }
}
