using System.Collections.ObjectModel;
using MaydayTestObjectMother = MaydayTests.Integration.Domain.Base.TestObjectMother;
using TestSupport;
using Generic;
using Mayday.Domain;
using Mayday.Domain.Components;
using Mayday.Domain.MotionPlanning;
using MaydayTests.Unit.Base;
using Moq;
using RobotDomain.Geometry;
using RobotDomain.Structures;
using RobotDomain.Time;
using UnitsNet;
using Xunit;
using static Mayday.Domain.MaydayLegId;

namespace MaydayTests.Unit.Domain;

public class DefaultMaydayStructureTests
{
    [Fact] 
    public void GivenSixUniqueLegs_WhenCreateMaydayRobot_ThenSucceeds()
    {
        // Given
        IList<Connection> connections = [];
        IList<Link> links = [];
        var legPostureByPositionMap = MaydayTestObjectMother.LegPostureByPositionMap;
        var thorax = Link.CreateThorax;

        Dictionary<MaydayLegId, MaydayLeg> legs = new()
        {
            { RightFront, new(connections, links, legPostureByPositionMap) },
            { RightCenter, new(connections, links, legPostureByPositionMap) },
            { RightBack, new(connections, links, legPostureByPositionMap) },
            { LeftFront, new(connections, links, legPostureByPositionMap) },
            { LeftCenter, new(connections, links, legPostureByPositionMap) },
            { LeftBack, new(connections, links, legPostureByPositionMap) }
        };

        // When
        DefaultMaydayStructure may = new(thorax, legs);

        // Then
        Assert.True(may != null);
    }

    [Fact]
    public void GivenMaydayRobotWithMockLegs_WhenSetPosture_ThenCallsSetPostureOnAllLegs()
    {
        // Given
        var thorax = Link.CreateThorax;
        var legPostureByPositionMap = MaydayTestObjectMother.LegPostureByPositionMap;
        Dictionary<MaydayLegId, Mock<MaydayLeg>> mockLegsDict = new();
        AllLegIds.ToList().ForEach(id => mockLegsDict.Add(id,
            new(new List<Connection>(), new List<Link>(), legPostureByPositionMap)));
        var legsDict = mockLegsDict.MapValue(ml => ml.Object);
        
        DefaultMaydayStructure may = new(thorax, legsDict);
        
        // When
        var postureTimed = Timed<MaydayLegPosture>.Passed(MaydayLegPosture.Standing);
        may.SetPostureForAllLegs(postureTimed);

        // Then
        mockLegsDict.ToList().ForEach(kvp => 
            kvp.Value.Verify(l => l.SetPosture(postureTimed), Times.Once));
        
    }

    [Fact]
    public void GivenMaydayStructure_WhenGetTransformsOfCoxaMotors_ThenReturnsCorrectTransformsInThoraxFrame()
    {
        // Given
        var mayStructure = MaydayStructureFactory.CreateEcho();
        
        // When
        var coxaMotorTransforms = mayStructure.GetTransformsOf(LinkName.CoxaMotor);

        // Then
        foreach (var legId in AllLegIds)
        {
            var actualTransform = coxaMotorTransforms.ToLegDict()[legId];
            var expectedTransform = Thorax.TransformFor(legId);

            TestObjectFactory.AssertTransformEqual("testidfoo", expectedTransform, actualTransform);
        }
    }

    [Fact]
    public void GivenStructureWithStandingPosture__WhenGetCurrentLean__ThenIsZero()
    {
        // Given
        var mayStructure = MaydayStructureFactory.CreateEcho();
        
        var standingPostureCommand = Timed<MaydayLegPosture>.Passed(MaydayLegPosture.StandingWide);
        mayStructure.SetPostureForAllLegs(standingPostureCommand);
        
        // When
        var actualLean = mayStructure.GetCurrentLean();
        
        // Then
        // The z value is unknown, so just use the actual z.
        var expectedLeanXyz = Xyz.Zero with {Z = actualLean.Xyz.Z};
        
        TestObjectFactory.AssertXyzEqual("testidfoo", expectedLeanXyz, actualLean.Xyz);
    }
    
    // TODO: Test GetCurrentLean.Z by SetTipPositionsTo() in a circle, but with known Z. 

    [Fact]
    public void GivenStandingStillMotion_WhenSetStance_ThenEachLegIsGivenItsNominalFootprintInItsOwnFrame()
    {
        // Given
        RecordingLegPostureByPositionMap recordingMap = new();
        var mayStructure = new MaydayStructureFactory(
            new MaydayLegFactory(new EchoJointFactory(), recordingMap)).CreateDefault();

        var motion = Motion.StandingStill;

        // When
        mayStructure.SetStance(Timed<Motion>.Passed(motion));

        // Then
        var expectedTipPositionsInLegFrames = AllLegIds
            .Select(legId => Stance.GetTipPositionInThoraxFrameFor(legId, motion).ViewedFrom(legId));

        foreach (var expected in expectedTipPositionsInLegFrames)
            Assert.Contains(
                recordingMap.RequestedTipPositions,
                actual => actual.IsAlmostEqual(expected, Length.FromMillimeters(0.1)));
    }

    [Fact]
    public void GivenStanceSetTwice_WhenSetStance_ThenBothRoundsRequestTheSameTipPositions()
    {
        // Given
        RecordingLegPostureByPositionMap recordingMap = new();
        var mayStructure = new MaydayStructureFactory(
            new MaydayLegFactory(new EchoJointFactory(), recordingMap)).CreateDefault();

        var motionTimed = Timed<Motion>.Passed(Motion.StandingStill);

        mayStructure.SetStance(motionTimed);
        var firstRound = recordingMap.RequestedTipPositions.ToList();
        recordingMap.Clear();

        // When
        mayStructure.SetStance(motionTimed);

        // Then
        Assert.Equal(firstRound, recordingMap.RequestedTipPositions);
    }

    static readonly DateTimeOffset T0 = new(2026, 12, 19, 12, 0, 0, TimeSpan.Zero);

    [Fact]
    public void GivenLegsLaggingBehindTheirGoals_WhenGetCommandedPostures_ThenAreTheGoalsTimedByTheLatestGoal()
    {
        // Given
        var structure = CreateStructureOfLegsLaggingAtSittingBehindGoals(LaggingLegGoals);

        // When
        var actual = structure.GetCommandedPostures();

        // Then
        Timed<MaydayStructureSet<MaydayLegPosture>> expected = new(
            ArrivalTime: T0.AddSeconds(6), IssueTime: T0.AddSeconds(5), LaggingLegGoals.Map(g => g.Target));
        Assert.Equal(expected, actual);
    }

    [Fact]
    public void GivenLegsLaggingBehindTheirGoals_WhenGetCommandedTipPositions_ThenAreTheTipsOfTheGoalPostures()
    {
        // Given
        var structure = CreateStructureOfLegsLaggingAtSittingBehindGoals(LaggingLegGoals);

        // When
        var actual = structure.GetCommandedTipPositions();

        // Then
        var expectedTips = TipPositionsOfEchoStructureIn(LaggingLegGoals.Map(g => g.Target));
        var measuredTips = TipPositionsOfEchoStructureIn(MaydayStructureSet<MaydayLegPosture>.FromSingle(
            MaydayLegPosture.Sitting));

        Assert.Equal(T0.AddSeconds(6), actual.ArrivalTime);
        Assert.Equal(T0.AddSeconds(5), actual.IssueTime);
        foreach (var legId in AllLegIds)
        {
            TestObjectFactory.AssertXyzEqual(
                legId.ToString(), expectedTips[legId], actual.Target[legId], Length.FromMicrometers(1));
            Assert.True(
                (actual.Target[legId] - measuredTips[legId]).Length > Length.FromCentimeters(1),
                $"{legId}: the goal tip should be far from the measured one, or the test tells them apart by luck");
        }
    }

    // Each leg's goal differs in its coxa angle, and the latest arrival and issue times are neither the first leg's
    // nor the last leg's.
    static readonly MaydayStructureSet<Timed<MaydayLegPosture>> LaggingLegGoals = new(
        RF: GoalFor(Angle.FromRevolutions(0.00), arrivalAfterT0: TimeSpan.FromSeconds(3)),
        RC: GoalFor(Angle.FromRevolutions(0.02), arrivalAfterT0: TimeSpan.FromSeconds(6)),
        RB: GoalFor(Angle.FromRevolutions(0.04), arrivalAfterT0: TimeSpan.FromSeconds(1)),
        LF: GoalFor(Angle.FromRevolutions(-0.02), arrivalAfterT0: TimeSpan.FromSeconds(4)),
        LC: GoalFor(Angle.FromRevolutions(-0.04), arrivalAfterT0: TimeSpan.FromSeconds(2)),
        LB: GoalFor(Angle.FromRevolutions(0.06), arrivalAfterT0: TimeSpan.FromSeconds(5)));

    // Issued one second before it arrives.
    static Timed<MaydayLegPosture> GoalFor(Angle coxaAngle, TimeSpan arrivalAfterT0) => new(
        ArrivalTime: T0 + arrivalAfterT0,
        IssueTime: T0 + arrivalAfterT0 - TimeSpan.FromSeconds(1),
        new MaydayLegPosture(
            coxaAngle, FemurAngle: Angle.FromRevolutions(-0.2), TibiaAngle: Angle.FromRevolutions(-0.2)));

    /// <summary>
    /// A structure whose legs measure <see cref="MaydayLegPosture.Sitting"/> whatever they are told, like servos that
    /// lag forever, after each leg was given its goal.
    /// </summary>
    static DefaultMaydayStructure CreateStructureOfLegsLaggingAtSittingBehindGoals(
        MaydayStructureSet<Timed<MaydayLegPosture>> goals)
    {
        var legs = AllLegIds.ToDictionary(
            legId => legId,
            _ => new MaydayLeg(
                MaydayLegPosture.Sitting.AsListOfGoalAngles().Select(Connection (a) => new FakeJoint(a)).ToList(),
                [],
                MaydayTestObjectMother.LegPostureByPositionMap));

        legs.ForEach(kvp => kvp.Value.SetPosture(goals[kvp.Key]));

        return new(Link.CreateThorax, legs);
    }

    static MaydayStructureSet<Xyz> TipPositionsOfEchoStructureIn(MaydayStructureSet<MaydayLegPosture> postures)
    {
        var echo = MaydayStructureFactory.CreateEcho();
        echo.SetPosture(Timed<MaydayStructurePosture>.Passed(MaydayStructurePosture.FromSet(postures)));

        return echo.GetPositionsOf(LinkName.Tip);
    }

    /// <summary>
    /// Records requested tip positions, so stance geometry can be verified
    /// without depending on a populated inverse kinematics map.
    /// </summary>
    class RecordingLegPostureByPositionMap : LegPostureByPositionMap
    {
        readonly List<Xyz> _requestedTipPositions = [];

        public IReadOnlyList<Xyz> RequestedTipPositions => _requestedTipPositions;

        public void Clear() => _requestedTipPositions.Clear();

        public MaydayLegPosture GetFor(Xyz tipPosition, MaydayLegPosture currentPosture)
        {
            _requestedTipPositions.Add(tipPosition);

            return currentPosture;
        }

        public bool Covers(Xyz tipPosition) => true;
    }
}
