using Dynamixel;
using JetBrains.Annotations;
using LanguageExt;
using Mayday.Domain;
using Mayday.Domain.MotionPlanning;
using MaydayTests.Integration.Domain.MotionPlanning.Base;
using RobotDomain.Time;
using TestSupport;
using Xunit;
using Xunit.Abstractions;
using MaydayTestObjectMother = MaydayTests.Integration.Domain.Base.TestObjectMother;

namespace MaydayTests.Integration.Domain.MotionPlanning;

/// <summary>
/// Stands an echo and the real Mayday up and sits them down three times through the planner's goal, as a caller does.
/// The echo twin runs the planner's own loop beside the thread that sets the goals; on the robot, the person watching
/// says whether a foot dragged or a servo failed.
/// </summary>
// The echo twin's planner ticks on a clock that runs by itself, so these run without parallel tests.
[Collection(nameof(WallClockCollection))]
[TestSubject(typeof(TrackingMaydayMotionPlanner))]
public class SitDownStandUpManualTests(ITestOutputHelper output)
{
    const int Rounds = 3;
    static readonly TimeSpan TrackingStopTime = TimeSpan.FromSeconds(1);
    static readonly ConsoleWindowHumanPrompt Prompt = new(timeout: TimeSpan.FromMinutes(10));
    readonly HumanVerifier _human = new(Prompt, output);

    [Fact]
    public void GivenSittingEchoRobotWithAStartedPlanner_WhenStandingUpAndSittingDownThreeTimes_ThenItGetsThereEachTimeAndTurnsIdle()
    {
        // Given
        AcceleratedClock clock = new(speed: 5);
        using CancellationTokenSource trackingCts = new();
        var structure = MaydayTestObjectMother.CreateEchoStructureWithDefaultMap();
        structure.SetPostureForAllLegs(Timed<MaydayLegPosture>.Passed(MaydayLegPosture.Sitting));
        var planner = MaydayTestObjectMother.CreatePlannerWithDefaultMap(structure, clock);
        planner.Start(trackingCts.Token);
        SittingAndStanding robot = new(planner, clock);

        // When
        var exception = Record.Exception(() =>
        {
            for (var round = 0; round < Rounds; round++)
            {
                var start = clock.GetTimestamp();
                robot.StandUp();
                var stood = clock.GetTimestamp();
                robot.SitDown();
                output.WriteLine(
                    $"Stood up in {clock.GetElapsedTime(start, stood).TotalSeconds:F1} s, "
                    + $"sat down in {clock.GetElapsedTime(stood).TotalSeconds:F1} s.");
            }
        });
        trackingCts.Cancel();

        // Then: each move throws unless the robot gets there.
        Assert.Null(exception);
        Assert.True(planner.Goal.IsNone);
        Assert.True(planner.Status.IsIdle);
    }

    [ManualRobotFact]
    public void GivenSittingRobot_WhenStandingUpAndSittingDownThreeTimes_ThenNoFootDragsAndNoServoFails()
    {
        // Given
        using CancellationTokenSource jointsCts = new();
        using CancellationTokenSource trackingCts = new();
        using var jointFactory = DynamixelJointFactory
            .Create(JointLimits.Defaults.SpeedMax, jointsCts, TimeProvider.System, new FailFastFatalErrorHandler())
            .RunUnsafe();
        var structure = new MaydayStructureFactory(
                new MaydayLegFactory(jointFactory, MaydayTestObjectMother.DefaultLegPostureByPositionMap))
            .CreateDefault();
        var planner = MaydayTestObjectMother.CreatePlannerWithDefaultMap(
            structure, TimeProvider.System, fatalErrorHandler: new FailFastFatalErrorHandler());
        SittingAndStanding robot = new(planner, TimeProvider.System);

        // A failed assertion or an unanswered prompt still sits the robot down before the joints are released.
        try
        {
            _human.Confirm(
                "Is Mayday sitting on its belly on the floor, with at least 0.3 m of clear space around it?",
                "Precondition: Mayday was not sitting with clear space around it.");
            planner.Start(trackingCts.Token);

            for (var round = 1; round <= Rounds; round++)
            {
                // When
                _human.Tell($"Round {round} of {Rounds}: standing up.");
                robot.StandUp();

                // Then
                _human.Confirm(
                    $"Did the feet step out, the body rise to about {Motion.StandingStill.Lean.Xyz.Z.Meters:F2} m and the "
                        + "feet step in, without a foot dragging over the floor while it carried weight?",
                    $"Round {round}: Mayday did not stand up without dragging a foot.");

                // When
                _human.Tell($"Round {round} of {Rounds}: sitting down.");
                robot.SitDown();

                // Then
                _human.Confirm(
                    "Did the feet step out and the body sink softly to the floor, without a foot dragging over the floor "
                        + "while it carried weight?",
                    $"Round {round}: Mayday did not sit down without dragging a foot.");
            }

            _human.Confirm(
                "Are all servos still holding, with none blinking red?",
                "A servo failed while Mayday stood up and sat down.");
        }
        finally
        {
            robot.TrySitDown();
            trackingCts.Cancel();
            Thread.Sleep(TrackingStopTime);
            jointsCts.Cancel();
        }
    }
}
