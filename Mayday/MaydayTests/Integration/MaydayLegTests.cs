using Mayday.Domain;
using Mayday.Domain.Components;
using Mayday.Domain.MotionPlanning;
using MaydayTests.Integration.Base;
using RobotDomain.Geometry;
using RobotDomain.Structures;
using RobotDomain.Time;
using TestSupport;
using UnitsNet;
using Xunit;
using Xunit.Abstractions;
using static TestSupport.TestObjectFactory;
using Length = UnitsNet.Length;
using TestObjectMother = MaydayTests.Integration.Domain.Base.TestObjectMother;

namespace MaydayTests.Integration;

public class MaydayLegTests
{
    readonly ITestOutputHelper _testOutputHelper;
    readonly HumanVerifier _human;

    public MaydayLegTests(ITestOutputHelper testOutputHelper)
    {
        _testOutputHelper = testOutputHelper;
        _human = new HumanVerifier(Prompt, testOutputHelper);
    }

    static readonly TimeProvider TimeProvider = TimeProvider.System;

    // For the servos to settle once their goals have arrived.
    static readonly TimeSpan SettleTime = TimeSpan.FromSeconds(0.5);

    // One window for every test in the class; each test's verifier writes the answers to that test's output.
    static readonly ConsoleWindowHumanPrompt Prompt = new(timeout: TimeSpan.FromMinutes(10));

    /// <summary>
    /// Every link of every leg, measured on the real robot in one posture. The rows are leg-frame transforms; the
    /// structure reports body-frame ones, so each is placed at its leg's mount on the thorax before comparing.
    /// </summary>
    [PhysicalRobotFact]
    void GivenRobot_WhenAllLegsMoveToNeutral_ThenEveryLinkIsWhereTheModelSaysAndNoServoFails()
    {
        // Given
        using var mayday = ConnectedMayday.Connect(TestObjectMother.LegPostureByPositionMap);

        // Sitting again before the port is released, because the servos keep holding their last goal, and in Neutral
        // the femurs carry the robot on their longest lever.
        try
        {
            // When
            mayday.MoveTo(MaydayLegPosture.Neutral, TimeSpan.FromSeconds(1));
            Thread.Sleep(SettleTime);

            // Then
            JointTracking.AssertAtCommandedAngles(mayday.Structure, JointTolerance, "In Neutral", _testOutputHelper);
            foreach (var row in TestObjectFactory.DataFor_GivenLegWithJointsAtZero_WhenGetLinkTransform_ThenReturnsExpected())
            {
                var (linkName, expectedInLegFrame) = ((LinkName)row[1], (Transform)row[2]);
                var actualTransforms = mayday.Structure.GetTransformsOf(linkName);
                foreach (var legId in MaydayLegId.AllLegIds)
                    AssertTransformEqual(
                        $"{legId} {linkName}", Thorax.TransformFor(legId) + expectedInLegFrame, actualTransforms[legId]);
            }

            mayday.AssertNoHardwareErrors();
        }
        finally
        {
            mayday.Sit();
        }
    }

    static readonly Angle JointTolerance = Angle.FromRevolutions(0.01);

    [ManualRobotFact]
    void GivenTipsAtStanceWidth_WhenMoveAllTipsDownThenUp_ThenAllTipsMoveVertically()
    {
        // Given
        using var mayday = ConnectedMayday.Connect(TestObjectMother.LegPostureByPositionMap);
        // Never started, so always idle.
        DefaultMaydayDirectMotionCommander directMotionCommander = new(
            mayday.Structure, TestObjectMother.CreatePlannerWithDefaultMap(mayday.Structure, TimeProvider));
        var minZ = Length.FromMeters(-0.22); // -0.22
        var maxZ = Length.FromMeters(0.18); // 0.2
        var deltaZ = Length.FromMeters(0.01);
        var stanceWidth = Length.FromMeters(0.125);
        var timeStep = TimeSpan.FromSeconds(0.125);

        // When
        for (var z = maxZ; z > minZ; z -= deltaZ)
        {
            var tipPositions = MaydayStructureSet<Xyz>.FromSingle(new Xyz(stanceWidth, Length.Zero, z));
            var tipPositionsTimed = TimeProvider.ScheduleIn(tipPositions, timeStep);
            _testOutputHelper.WriteLine($"{TimeProvider.GetUtcNow()}: Setting tip positions to {tipPositionsTimed}");

            directMotionCommander.SetTipPositionsForLegs(tipPositionsTimed);
            _testOutputHelper.WriteLine($"{TimeProvider.GetUtcNow()}: Sleeping");
            Thread.Sleep(timeStep);
        }

        for (var x = minZ; x < maxZ; x += deltaZ)
        {
            var tipPositions = MaydayStructureSet<Xyz>.FromSingle(new Xyz(stanceWidth, Length.Zero, x));
            var tipPositionsTimed = TimeProvider.ScheduleIn(tipPositions, timeStep);
            _testOutputHelper.WriteLine($"{TimeProvider.GetUtcNow()}: Setting tip positions to {tipPositionsTimed}");

            directMotionCommander.SetTipPositionsForLegs(tipPositionsTimed);
            _testOutputHelper.WriteLine($"{TimeProvider.GetUtcNow()}: Sleeping");
            Thread.Sleep(timeStep);
        }

        // Then
        _human.Confirm(
            "Did all six leg tips move straight down about 40 cm and then straight back up, without jerks?",
            "The person watching saw a leg tip that did not move straight down and up.");
    }
}
