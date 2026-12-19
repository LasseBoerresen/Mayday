using Mayday.Domain;
using MaydayTestObjectMother = MaydayTests.Integration.Domain.Base.TestObjectMother;
using Moq;
using RobotDomain.Geometry;
using RobotDomain.Structures;
using RobotDomain.Time;
using MaydayTests.Unit.Base;
using UnitsNet;
using Xunit;
using Xunit.Abstractions;
using static RobotDomain.Structures.LinkName;
using static TestSupport.TestObjectFactory;
using TestSupport;
using RotationDirection = RobotDomain.Structures.RotationDirection;

namespace MaydayTests.Unit.Domain;

public class MaydayLegTests
{
    readonly ITestOutputHelper _testOutputHelper;
    readonly Mock<JointFactory> _mockJointFactory;

    public MaydayLegTests(ITestOutputHelper testOutputHelper)
    {
        _testOutputHelper = testOutputHelper;
        _mockJointFactory = new();
    }

    public static TheoryData<string, MaydayLegPosture>
        DataForGivenLegWithFakeJointsOfAngle_WhenGetPosture_ThenReturnPostureWithThose()
    {
        return new()
        {
            { "0", new(Angle.FromRevolutions(0.0), Angle.FromRevolutions(0.0), Angle.FromRevolutions(0.0)) },
            { "1", new(Angle.FromRevolutions(0.5), Angle.FromRevolutions(0.5), Angle.FromRevolutions(0.5)) },
            { "2", new(Angle.FromRevolutions(0.1), Angle.FromRevolutions(0.2), Angle.FromRevolutions(0.3)) },
        };
    }

    [Theory]
    [MemberData(nameof(DataForGivenLegWithFakeJointsOfAngle_WhenGetPosture_ThenReturnPostureWithThose))]
    public void GivenLegWithFakeJointsOfAngle_WhenGetPosture_ThenReturnPostureWithThose(
        string testId,
        MaydayLegPosture givenPosture)
    {
        _testOutputHelper.WriteLine($"{nameof(testId)}: {testId}");

        // Given
        var fakeJoints = givenPosture.AsListOfGoalAngles().Select(a => (Connection)new FakeJoint(a)).ToList();
        MaydayLeg leg = new(fakeJoints, [], MaydayTestObjectMother.LegPostureByPositionMap);

        // When
        var actual = leg.GetPosture();

        // Then
        var expected = givenPosture;
        Assert.Equal(expected, actual);
    }

    [Fact]
    public void GivenJointGoalsAwayFromMeasuredAngles_WhenGetGoalPosture_ThenReturnsGoalsTimedByTheLatestGoal()
    {
        // Given
        var fakeJoints = MaydayLegPosture.Sitting.AsListOfGoalAngles().Select(a => new FakeJoint(a)).ToList();
        MaydayLeg leg = new(
            fakeJoints.Cast<Connection>().ToList(), [], MaydayTestObjectMother.LegPostureByPositionMap);

        var goal = MaydayLegPosture.FromRevolutions(coxaAngle: 0.05, femurAngle: -0.2, tibiaAngle: -0.2);
        var t0 = new DateTimeOffset(2026, 12, 19, 12, 0, 0, TimeSpan.Zero);
        fakeJoints[0].SetAngleGoal(new(t0.AddSeconds(3), t0.AddSeconds(1), goal.CoxaAngle));
        fakeJoints[1].SetAngleGoal(new(t0.AddSeconds(5), t0, goal.FemurAngle));
        fakeJoints[2].SetAngleGoal(new(t0.AddSeconds(4), t0.AddSeconds(2), goal.TibiaAngle));

        // When
        var actual = leg.GetGoalPosture();

        // Then
        Timed<MaydayLegPosture> expected = new(ArrivalTime: t0.AddSeconds(5), IssueTime: t0.AddSeconds(2), goal);
        Assert.Equal(expected, actual);
    }

    [Fact]
    public void GivenGoalPostureAwayFromMeasured_WhenMoveTipPositionTo_ThenLooksUpClosestToTheGoalPosture()
    {
        // Given
        Mock<LegPostureByPositionMap> map = new();
        map.Setup(m => m.GetFor(It.IsAny<Xyz>(), It.IsAny<MaydayLegPosture>())).Returns(MaydayLegPosture.Standing);

        var fakeJoints = MaydayLegPosture.Sitting.AsListOfGoalAngles()
            .Select(Connection (a) => new FakeJoint(a)).ToList();
        MaydayLeg leg = new(fakeJoints, [], map.Object);

        var goal = MaydayLegPosture.FromRevolutions(coxaAngle: 0.05, femurAngle: -0.2, tibiaAngle: -0.2);
        leg.SetPosture(Timed<MaydayLegPosture>.Passed(goal));

        Xyz target = new(0.2, 0.0, -0.1);

        // When
        leg.MoveTipPositionTo(Timed<Xyz>.Passed(target));

        // Then
        map.Verify(m => m.GetFor(target, goal), Times.Once);
    }

    public static TheoryData<string, MaydayLegPosture> DataForGivenLeg_WhenSetPosture_ThenSetsJointsWithAngleGoals()
    {        return new()
        {
            { "0", MaydayLegPosture.FromRevolutions(coxaAngle: 0.0, femurAngle: 0.0, tibiaAngle: 0.0) },
            { "1", MaydayLegPosture.FromRevolutions(coxaAngle: 0.5, femurAngle: 0.5, tibiaAngle: 0.5) },
            { "2", MaydayLegPosture.FromRevolutions(coxaAngle: 0.1, femurAngle: 0.2, tibiaAngle: 0.3) },
        };
    }


    [Theory]
    [MemberData(nameof(DataForGivenLeg_WhenSetPosture_ThenSetsJointsWithAngleGoals))]
    public void GivenLeg_WhenSetPosture_ThenSetsJointsWithAngleGoals(
        string testId,
        MaydayLegPosture givenPosture)
    {
        _testOutputHelper.WriteLine($"{nameof(testId)}: {testId}");

        // Given
        List<Mock<Joint>> mockJoints = [CreateMockJoint(), CreateMockJoint(), CreateMockJoint()];
        MaydayLeg leg = new(mockJoints.Select(mj => (Connection)mj.Object).ToList(), [], MaydayTestObjectMother.LegPostureByPositionMap);

        // When
        leg.SetPosture(Timed<MaydayLegPosture>.Passed(givenPosture));

        // Then
        mockJoints
            .Zip(givenPosture.AsListOfGoalAngles(), (joint, angleGoal) => (joint, angleGoal))
            .ToList()
            .ForEach(pair => pair.joint.Verify(j => j.SetAngleGoal(Timed<Angle>.Passed(pair.angleGoal)), Times.Once));
    }

    [Fact]
    void GivenLegIdLeftFront_WhenCreateLegWithId_ThenCallsJointFactoryWithIds1And2And3()
    {
        // Given
        MaydayLegId legId = MaydayLegId.LeftFront;

        // When
        _ = new MaydayLegFactory(_mockJointFactory.Object, MaydayTestObjectMother.LegPostureByPositionMap)
            .CreateLeg(legId);

        // Then
        VerifyJointFactoryCreateJointId(new(1));
        VerifyJointFactoryCreateJointId(new(2));
        VerifyJointFactoryCreateJointId(new(3));
    }

    [Fact]
    void GivenLegIdRightBack_WhenCreateLegWithId_ThenCallsJointFactoryWithIds16And17And18()
    {
        // Given
        MaydayLegId legId = MaydayLegId.RightBack;

        // When
        _ = new MaydayLegFactory(_mockJointFactory.Object, MaydayTestObjectMother.LegPostureByPositionMap)
            .CreateLeg(legId);

        // Then
        VerifyJointFactoryCreateJointId(new(16));
        VerifyJointFactoryCreateJointId(new(17));
        VerifyJointFactoryCreateJointId(new(18));
    }

    void VerifyJointFactoryCreateJointId(JointId id)
    {
        _mockJointFactory.Verify(jf => 
            jf.New(
                It.IsAny<Link>(), 
                It.IsAny<Link>(), 
                It.IsAny<Transform>(), 
                id,
                It.IsAny<RotationDirection>(),
                It.IsAny<AttachmentOrder>()), 
            Times.Once);
    }

    [Fact]
    void GivenMockJointFactory_WhenCreateAll_ThenReturns6Legs()
    {
        // Given

        // When 
        var actualLegsDict = new MaydayLegFactory(_mockJointFactory.Object, MaydayTestObjectMother.LegPostureByPositionMap)
            .CreateAll();

        // Then
        Assert.Equal(6, actualLegsDict.Count);
    }

    [Fact]
    void GivenQuarterRevolutionStep_WhenApplyForJointAngleRanges_ThenVisitsGridInsideDefaultJointLimits()
    {
        // Given
        var angleStep = Angle.FromRevolutions(0.25);
        List<MaydayLegPosture> visited = [];

        // When
        MaydayLeg.ApplyForJointAngleRanges(visited.Add, angleStep);

        // Then
        // Each range runs from its minimum, included, to its maximum, excluded: one coxa angle (-0.125 rev) and four
        // femur and tibia angles each (-0.4, -0.15, 0.1 and 0.35 rev).
        var limits = JointLimits.Defaults;
        Assert.Equal(16, visited.Count);
        Assert.Equal(new MaydayLegPosture(limits.CoxaMin, limits.FemurMin, limits.TibiaMin), visited[0]);
        Assert.All(visited, posture =>
        {
            Assert.InRange(posture.CoxaAngle, limits.CoxaMin, limits.CoxaMax);
            Assert.InRange(posture.FemurAngle, limits.FemurMin, limits.FemurMax);
            Assert.InRange(posture.TibiaAngle, limits.TibiaMin, limits.TibiaMax);
        });
    }

    public static TheoryData<string, LinkName, Transform>
        DataFor_GivenLegWithJointsAtZero_WhenGetLinkTransform_ThenReturnsExpected()
    {
        return TestObjectFactory.DataFor_GivenLegWithJointsAtZero_WhenGetLinkTransform_ThenReturnsExpected();
    }

    [Theory]
    [MemberData(nameof(DataFor_GivenLegWithJointsAtZero_WhenGetLinkTransform_ThenReturnsExpected))]
    void GivenLegWithJointsAtZero_WhenGetLinkTransform_ThenReturnsExpected(
    string testId, LinkName linkName, Transform expectedTransform)
    {
        // Given
        var leg = CreateEchoMaydayLegFactoryWithJointsAt(JointState.Zero)
            .CreateLeg(new(Side.Left, SidePosition.Center));

        // When
        var actualTransform = leg.GetTransformOf(leg.LinkFromName(linkName));

        // Then
        AssertTransformEqual(testId, expectedTransform, actualTransform);
    }
    
    public static TheoryData<string, LinkName, Transform>
        DataFor_GivenLegWithJointsAtZeroButFirstAt0_25_WhenGetLinkTransform_ThenReturnsExpected()
    {
        return new()
        {
            { "0", CoxaMotor, Transform.Zero},
            { "1", Coxa,       new(new(0, 0, 0), Q.FromRpy(new(0, 0, 0.25 )))},
            { "2", FemurMotor, new(new(0, 0.033, -0.013), Q.FromRpy(new(-0.25, 0.25, 0.25 )))},
            { "3", Femur,      new(new(0, 0.033, -0.013), Q.FromRpy(new(0.0, 0.0, 0.25)))},
            { "4", TibiaMotor, new(new(0, 0.115, 0.02), Q.FromRpy(new(0.25, -0.125, 0.75)))},
            { "5", Tibia,      new(new(0, 0.135, 0.02), Q.FromRpy(new(0.0, 0.125 , 0.25)))},
            { "6", Tip,        new(new(0, 0.165, -0.125), Q.FromRpy(new(0.0, 0.29166, 0.25)))}, 
        };
    }

    [Theory]
    [MemberData(nameof(DataFor_GivenLegWithJointsAtZeroButFirstAt0_25_WhenGetLinkTransform_ThenReturnsExpected))]
    void GivenLegWithJointsAtZeroButFirstAt0_25_WhenGetLinkTransform_ThenReturnsExpected(
        string testId, LinkName linkName, Transform expectedTransform)
    {
        // Given
        var leg = CreateEchoMaydayLegFactoryWithJointsAt(JointState.Zero)
            .CreateLeg(new(Side.Left, SidePosition.Center));

        var targetPosture = leg.GetPosture() with {CoxaAngle = Angle.FromRevolutions(0.25)};
        leg.SetPosture(Timed<MaydayLegPosture>.Passed(targetPosture));
        
        // When
        var actualTransform = leg.GetTransformOf(leg.LinkFromName(linkName));

        // Then
        AssertTransformEqual(testId, expectedTransform, actualTransform);
    }

    public static TheoryData<string, LinkName, Transform> 
        DataFor_GivenStraightLeg__WhenGetLinkTransform__ThenReturnsExpected()
    {
        return new()
        {
            { "0", CoxaMotor, Transform.Zero},
            { "1", Coxa, Transform.Zero},
            { "2", FemurMotor, new(new(0.033, 0, -0.013), Q.FromRpy(new(-0.25, 0.2500, 0.0 )))},
            { "3", Femur,      new(new(0.033, 0, -0.013), Q.FromRpy(new( 0.00, 0.0625, 0.0)))},
            { "4", TibiaMotor, new(new(0.115, 0, -0.013), Q.FromRpy(new( 0.25, 0.0000, 0.5)))},
            { "5", Tibia,      new(new(0.135, 0,  0.010), Q.FromRpy(new( 0.00, 0.0000, 0.0)))},
            { "6", Tip,        new(new(0.260, 0, -0.080), Q.FromRpy(new( 0.00, 0.1666, 0.0)))}, 
        };
    }

    [Theory]
    [MemberData(nameof(DataFor_GivenStraightLeg__WhenGetLinkTransform__ThenReturnsExpected))]
    void GivenStraightLeg__WhenGetLinkTransform__ThenReturnsExpected(
        string testId, LinkName linkName, Transform expectedTransform)
    {
        // Given
        var leg = CreateEchoMaydayLegFactoryWithJointsAt(JointState.Zero)
            .CreateLeg(new(Side.Left, SidePosition.Center));

        leg.SetPosture(Timed<MaydayLegPosture>.Passed(MaydayLegPosture.Straight));
        
        // When
        var actualTransform = leg.GetTransformOf(leg.LinkFromName(linkName));

        // Then
        AssertTransformEqual(testId, expectedTransform, actualTransform);
    }
    
    public static TheoryData<string, LinkName, Transform>
        DataFor_GivenLegWithJointsAtZeroButFemurAtNeg0_0625_WhenGetLinkTransform_ThenReturnsExpected()
    {
        return new()
        {
            { "0", CoxaMotor, Transform.Zero},
            { "1", Coxa, Transform.Zero},
            { "2", FemurMotor, new(new(0.033, 0, -0.013), Q.FromRpy(new(-0.25, 0.25, 0 )))},
            { "3", Femur,      new(new(0.033, 0, -0.013), Q.FromRpy(new(0.0, 0.0625, 0.0)))},
            // Later positions are not easy to calculate. 
            // { "4", TibiaMotor, new(new(0.115, 0, -0.013), Q.FromRpy(new(0.25,  -0.4375, 0.5)))},
            // { "5", Tibia,      new(new(0.135, 0, -0.013), Q.FromRpy(new(0.0, 0.125 , 0.0)))},
            // { "6", Tip,        new(new(0.165, 0, -0.125), Q.FromRpy(new(0.0, 0.29166, 0.0)))}, 
        };
    }

    [Theory]
    [MemberData(nameof(DataFor_GivenLegWithJointsAtZeroButFemurAtNeg0_0625_WhenGetLinkTransform_ThenReturnsExpected))]
    void GivenLegWithJointsAtZeroButFemurAt0_0625_WhenGetLinkTransform_ThenReturnsExpected(
        string testId, LinkName linkName, Transform expectedTransform)
    {
        // Given
        var leg = CreateEchoMaydayLegFactoryWithJointsAt(JointState.Zero)
            .CreateLeg(new(Side.Left, SidePosition.Center));

        var targetPostures = leg.GetPosture() with {FemurAngle =  Angle.FromRevolutions(0.0625)};
        leg.SetPosture(Timed<MaydayLegPosture>.Passed(targetPostures));
        
        // When
        var actualTransform = leg.GetTransformOf(leg.LinkFromName(linkName));

        // Then
        AssertTransformEqual(testId, expectedTransform, actualTransform);
    }

    internal static MaydayLegFactory CreateEchoMaydayLegFactoryWithJointsAt(JointState jointState)
    {
        EchoJointFactory echoJointFactory = new();
        MaydayLegFactory maydayLegFactory = new(echoJointFactory, MaydayTestObjectMother.LegPostureByPositionMap);
        return maydayLegFactory;
    }
}
