using Dynamixel;
using JetBrains.Annotations;
using LanguageExt;
using Mayday.Domain;
using Mayday.Domain.MotionPlanning;
using MaydayTests.Integration.Domain.MotionPlanning.Base;
using RobotDomain.Geometry;
using RobotDomain.Time;
using TestSupport;
using UnitsNet;
using Xunit;
using Xunit.Abstractions;
using Length = UnitsNet.Length;
using MaydayTestObjectMother = MaydayTests.Integration.Domain.Base.TestObjectMother;

namespace MaydayTests.Integration.Domain.MotionPlanning;

/// <summary>
/// Walks the real Mayday through the planner at a commanded twist (MAY-121 Step 8): forward, backward and to the left
/// at 0.03 m/s and turning left in place at 0.02 rev/s for 10 s each, then stepping out to 1.2 times the default
/// stance width and back, and asks the person watching after each move whether it went the expected way and about
/// the expected distance, without a fall, a dragging foot or a foot under the body. Its echo twin in the gate,
/// <see cref="WalkingSequencePropertyTests"/>, walks the same <see cref="WalkingSequence"/>.
/// </summary>
[TestSubject(typeof(TrackingMaydayMotionPlanner))]
public class WalkingManualTests(ITestOutputHelper output)
{
    static readonly TimeProvider TimeProvider = TimeProvider.System;
    static readonly TimeSpan TrackingStopTime = TimeSpan.FromSeconds(1);
    // Well within the planner's 0.5 s goal timeout, so a walking goal never times out while it is held.
    static readonly TimeSpan RenewPeriod = TimeSpan.FromSeconds(0.2);
    // How far the robot may walk or turn from the expected distance or angle and still pass: its feet slip and its
    // legs sag, which the echo twin cannot show.
    const double Tolerance = 0.3;
    // One window for every test in the class; each test's verifier writes the answers to that test's output.
    static readonly ConsoleWindowHumanPrompt Prompt = new(timeout: TimeSpan.FromMinutes(10));
    readonly HumanVerifier _human = new(Prompt, output);

    [ManualRobotFact]
    public void GivenStandingRobot_WhenWalkingEachWayAndChangingTheStanceWidth_ThenItMovesAsCommanded()
    {
        // Given
        using CancellationTokenSource jointsCts = new();
        using CancellationTokenSource trackingCts = new();
        using var jointFactory = DynamixelJointFactory
            .Create(JointLimits.Defaults.SpeedMax, jointsCts, TimeProvider, new FailFastFatalErrorHandler())
            .RunUnsafe();
        var structure = new MaydayStructureFactory(
                new MaydayLegFactory(jointFactory, MaydayTestObjectMother.DefaultLegPostureByPositionMap))
            .CreateDefault();
        var planner = MaydayTestObjectMother.CreatePlannerWithDefaultMap(
            structure, TimeProvider, fatalErrorHandler: new FailFastFatalErrorHandler());
        var standUpSitDown = new StandUpSitDown(
            new DefaultMaydayDirectMotionCommander(structure, planner), planner, TimeProvider);

        // A failed assertion or an unanswered prompt still sits the robot down and stops tracking before the joints
        // are released.
        try
        {
            // As sway stands up: every foot through the air over its footprint, then the planner raises the body over
            // feet that stay put. It returns once the body stands, so the planner has ticked and its pose has started.
            _human.Tell("Standing up. The planner first works out where each leg can reach, about 2 s.");
            planner.Start(trackingCts.Token);
            standUpSitDown.StandUp(trackingCts.Token);

            _human.Confirm(
                "Is Mayday standing still on all six feet on the floor, body level, about "
                    + $"{Motion.StandingStill.Lean.Xyz.Z.Meters:F2} m above it, with at least 0.5 m of clear floor on "
                    + "every side?",
                "Precondition: Mayday did not stand still and level with room around it.");

            foreach (var move in WalkingSequence.Moves)
            {
                // When
                var before = planner.Status.Pose;
                _human.Tell($"{move}: {move.Description} for {WalkingSequence.MoveDuration.TotalSeconds:0} s.");
                Hold(planner, move.Motion, WalkingSequence.MoveDuration);
                Hold(planner, move.Settled, WalkingSequence.SettleDuration);
                var change = planner.Status.Pose - before;

                // Then
                _human.Tell(
                    $"The planner reckons the body moved {change.Xyz.Length.Meters:F3} m and turned "
                    + $"{change.Q.Angle.Revolutions:F3} rev.");
                var question = QuestionFor(move);
                _human.Confirm(question, $"The person watching did not see: {question}");
            }

            _human.Tell("Done. Sitting down.");
        }
        finally
        {
            SitDown(standUpSitDown);
            trackingCts.Cancel();
            Thread.Sleep(TrackingStopTime);
            jointsCts.Cancel();
        }
    }

    // The feet step to the rise width, the body lowers over them, the belly lands and the legs move through the air
    // to sitting. A failure is written out rather than thrown, so it does not hide the test's own failure; the robot
    // then stays where it is.
    static void SitDown(StandUpSitDown standUpSitDown)
    {
        try
        {
            standUpSitDown.SitDown(CancellationToken.None);
        }
        catch (Exception exception) when (exception is TimeoutException or InvalidOperationException)
        {
            Console.WriteLine($"Sitting down failed: {exception.Message}");
        }
    }

    // What the person watching is asked after a move: its direction and size, within the tolerance, and that the walk
    // stayed sound.
    static string QuestionFor(WalkingMove move)
    {
        var distance = move.ExpectedChange.Xyz.Length;
        var angle = move.ExpectedChange.Q.Angle;
        var size =
            distance > Length.Zero ? $"about {Band(distance.Meters)} m"
            : angle > Angle.Zero ? $"about {Band(angle.Revolutions)} rev"
            : $"to a stance {move.Motion.StanceRadius / Stance.DefaultStanceRadius:0.0} times the default, the feet "
              + $"about {move.Motion.StanceRadius.Meters:F2} m from the body's centre, without the body moving";

        return $"Did Mayday {move.Description}, {size}, without falling, dragging a foot or putting a foot under its "
            + "body?";
    }

    static string Band(double expected) =>
        $"{expected:F3} ({expected * (1 - Tolerance):F3} to {expected * (1 + Tolerance):F3})";

    // Sets the goal again every renew period, as a remote control that keeps confirming it does.
    static void Hold(TrackingMaydayMotionPlanner planner, Motion motion, TimeSpan duration)
    {
        var start = TimeProvider.GetTimestamp();
        while (TimeProvider.GetElapsedTime(start) < duration)
        {
            planner.Goal = TimeProvider.ScheduleIn(motion, RenewPeriod);
            Thread.Sleep(RenewPeriod);
        }
    }
}
