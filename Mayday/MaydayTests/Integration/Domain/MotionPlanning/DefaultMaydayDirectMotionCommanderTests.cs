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
        var commander = new DefaultMaydayDirectMotionCommander(structure, IdlePlanner(structure));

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
        var commander = new DefaultMaydayDirectMotionCommander(structure, IdlePlanner(structure));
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
        var commander = new DefaultMaydayDirectMotionCommander(structure, IdlePlanner(structure));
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
        var structure = MaydayTestObjectMother.CreateEchoStructureWithDefaultMap();
        var commander = new DefaultMaydayDirectMotionCommander(structure, IdlePlanner(structure));
        var tipDeltas = MaydayStructureSet<Xyz>.FromSingle(new Xyz(0.01, 0, 0));

        // When
        void MoveTips() => commander.MoveTipPositions(Timed<MaydayStructureSet<Xyz>>.Passed(tipDeltas));

        // Then
        Assert.Throws<NotSupportedException>(MoveTips);
    }

    public record CommandInput(TestId Id, Action<MaydayDirectMotionCommander> Command)
    {
        public override string ToString() => Id;
    }

    public static TheoryData<CommandInput> DataFor_GivenPlannerWithAGoal_WhenCommand_ThenRefusesAndLeavesTheLegs() =>
    [
        new("one posture for all legs", c => c.SetPosture(Timed<MaydayLegPosture>.Passed(MaydayLegPosture.Sitting))),
        new("a posture per leg", c => c.SetPosture(Timed<MaydayStructurePosture>.Passed(
            MaydayStructurePosture.FromSet(MaydayStructureSet<MaydayLegPosture>.FromSingle(MaydayLegPosture.Sitting))))),
        new("tip positions", c => c.SetTipPositionsForLegs(Timed<MaydayStructureSet<Xyz>>.Passed(
            Stance.GetTipPositionsInThoraxFrameFor(Motion.StandingStill)))),
        new("tip offsets", c => c.MoveTipPositions(Timed<MaydayStructureSet<Xyz>>.Passed(
            MaydayStructureSet<Xyz>.FromSingle(new Xyz(0.01, 0, 0))))),
    ];

    [Theory]
    [MemberData(nameof(DataFor_GivenPlannerWithAGoal_WhenCommand_ThenRefusesAndLeavesTheLegs))]
    public void GivenPlannerWithAGoal_WhenCommand_ThenRefusesAndLeavesTheLegs(CommandInput input)
    {
        // Given
        var structure = MaydayTestObjectMother.CreateEchoStructureWithDefaultMap();
        structure.SetPostureForAllLegs(Timed<MaydayLegPosture>.Passed(MaydayLegPosture.Standing));
        var planner = IdlePlanner(structure);
        planner.Goal = Timed<Motion>.Passed(Motion.StandingStill);
        var commander = new DefaultMaydayDirectMotionCommander(structure, planner);

        // When
        void Command() => input.Command(commander);

        // Then
        Assert.Throws<InvalidOperationException>(Command);
        Assert.All(structure.GetPostures(), posture => Assert.Equal(MaydayLegPosture.Standing, posture));
    }

    // Never started, so idle until a goal is set.
    static TrackingMaydayMotionPlanner IdlePlanner(MaydayStructure structure) =>
        MaydayTestObjectMother.CreatePlannerWithDefaultMap(structure, TimeProvider.System);
}
