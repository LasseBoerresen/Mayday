using JetBrains.Annotations;
using Mayday.Domain;
using Mayday.Domain.MotionPlanning;
using MaydayTests.Integration.Base;
using MaydayTests.Integration.Domain.MotionPlanning.Base;
using RobotDomain.Geometry;
using RobotDomain.Structures;
using RobotDomain.Time;
using TestSupport;
using UnitsNet;
using Xunit;
using Xunit.Abstractions;
using Length = UnitsNet.Length;
using MaydayTestObjectMother = MaydayTests.Integration.Domain.Base.TestObjectMother;

namespace MaydayTests.Integration.Domain.MotionPlanning;

/// <summary>
/// Stands Mayday up from sitting through the planner, steps every foot outward and back in place, and sits it down: on
/// the real robot, checked by its servos, and on echo joints, which predicts that run.
/// </summary>
[TestSubject(typeof(TrackingMaydayMotionPlanner))]
public class StandStepSitTests(ITestOutputHelper output)
{
    // Wide enough that every foot must step.
    static readonly Length WideStanceRadius = Stance.DefaultStanceRadius * 1.2;

    // For the servos to settle after the planner is there.
    static readonly TimeSpan RestDuration = TimeSpan.FromSeconds(1);
    static readonly TimeSpan TrackingStopTime = TimeSpan.FromSeconds(1);

    static readonly Angle JointTolerance = Angle.FromRevolutions(0.015);

    [PhysicalRobotFact]
    public void GivenSittingRobot_WhenStandingUpSteppingOutAndInAndSittingDown_ThenEveryJointFollowsAndNoServoFails()
    {
        // Given
        using CancellationTokenSource trackingCts = new();
        using var mayday = ConnectedMayday.Connect(MaydayTestObjectMother.DefaultLegPostureByPositionMap);
        mayday.Sit();
        var planner = MaydayTestObjectMother.CreatePlannerWithDefaultMap(
            mayday.Structure, TimeProvider.System, fatalErrorHandler: new FailFastFatalErrorHandler());
        SittingAndStanding robot = new(planner, TimeProvider.System);
        planner.Start(trackingCts.Token);

        // A failed assertion still sits the robot down and stops the planner before the joints are released.
        try
        {
            // When
            StandStepSit(robot, whenAtRest: when =>
            {
                Thread.Sleep(RestDuration);

                // Then
                JointTracking.AssertAtCommandedAngles(mayday.Structure, JointTolerance, when, output);
                mayday.AssertNoHardwareErrors();
            });
        }
        finally
        {
            robot.TrySitDown();
            trackingCts.Cancel();
            Thread.Sleep(TrackingStopTime);
        }
    }

    [Fact]
    public void GivenSittingEchoRobot_WhenStandingUpSteppingOutAndInAndSittingDown_ThenEveryTipIsWhereItsStepPutsIt()
    {
        // Given
        SimulatedClock clock = new();
        var structure = MaydayTestObjectMother.CreateEchoStructureWithDefaultMap();
        structure.SetPostureForAllLegs(Timed<MaydayLegPosture>.Passed(MaydayLegPosture.Sitting));
        PlannerTickedByTheClock planner = new(
            MaydayTestObjectMother.CreatePlannerWithDefaultMap(structure, clock), clock);
        planner.Start(CancellationToken.None);
        List<(Length Height, Length Radius)> rests = [];

        // When
        StandStepSit(new SittingAndStanding(planner, clock), whenAtRest: when =>
        {
            var tips = structure.GetPositionsOf(LinkName.Tip).ToList();
            rests.Add((
                Length.FromMeters(tips.Average(t => -t.Z.Meters)),
                Length.FromMeters(tips.Average(t => (t with { Z = Length.Zero }).Length.Meters))));
            output.WriteLine($"{when} at {clock.GetUtcNow():mm:ss}: {rests[^1]}");
        });

        // Then
        var standing = Motion.StandingStill.Lean.Xyz.Z;
        var expected = new[]
        {
            (standing, Stance.DefaultStanceRadius),
            (standing, WideStanceRadius),
            (standing, Stance.DefaultStanceRadius),
            (Motion.Sitting.Lean.Xyz.Z, WalkingParameters.Default.LowStanceWidth),
        };
        Assert.Equal(expected.Length, rests.Count);
        foreach (var ((height, radius), rest) in expected.Zip(rests))
        {
            // The posture map places tips only to about 0.01 m.
            TestObjectFactory.AssertLengthEqual("height", height, rest.Height);
            TestObjectFactory.AssertLengthEqual("stance radius", radius, rest.Radius);
        }
    }

    static void StandStepSit(SittingAndStanding robot, Action<string> whenAtRest)
    {
        robot.StandUp();
        whenAtRest("Standing up");
        robot.StepTo(WideStanceRadius);
        whenAtRest("Stepping out");
        robot.StepTo(Stance.DefaultStanceRadius);
        whenAtRest("Stepping back in");
        robot.SitDown();
        whenAtRest("Sitting down");
    }
}
