using System.Numerics;
using Dynamixel;
using JetBrains.Annotations;
using LanguageExt;
using Microsoft.Extensions.Time.Testing;
using Mayday.Domain;
using Mayday.Domain.MotionPlanning;
using MaydayTests.Integration.Domain.MotionPlanning.Base;
using RobotDomain.Geometry;
using RobotDomain.Time;
using TestSupport;
using UnitsNet;
using Xunit;
using Xunit.Abstractions;
using MaydayTestObjectMother = MaydayTests.Integration.Domain.Base.TestObjectMother;

namespace MaydayTests.Integration.Domain.MotionPlanning;

/// <summary>
/// Tilts and turns the real Mayday's body about one axis at a time, in 0.01 rev steps up to 0.02 rev and back, through
/// the planner with the measured reach budget, and asks the person watching whether it moved as expected. Each axis
/// has an echo twin in the gate that sets the same goals and checks the planner keeps them and every leg can reach its
/// footprint.
/// </summary>
[TestSubject(typeof(TrackingMaydayMotionPlanner))]
public class LeanManualTests(ITestOutputHelper output)
{
    static readonly TimeProvider TimeProvider = TimeProvider.System;
    // Each rotation step takes a third of the 2 s move and 1 s settle of the other manual tests.
    static readonly TimeSpan StepMoveDuration = TimeSpan.FromSeconds(2) / 3;
    static readonly TimeSpan StepSettleTime = TimeSpan.FromSeconds(1) / 3;
    static readonly TimeSpan TrackingStopTime = TimeSpan.FromSeconds(1);
    // One window for every test in the class; each test's verifier writes the answers to that test's output.
    static readonly ConsoleWindowHumanPrompt Prompt = new(timeout: TimeSpan.FromMinutes(10));
    readonly HumanVerifier _human = new(Prompt, output);

    static readonly Angle Step = Angle.FromRevolutions(0.01);
    // Within the measured budget (R0 = 0.025 rev), so the planner never clamps a step; the echo twin checks it.
    static readonly Angle TargetRotation = Angle.FromRevolutions(0.02);
    static readonly ReachBudget Budget = ReachBudget.Measured;
    static readonly string TargetRotationText = $"{TargetRotation.Revolutions:0.###} rev";

    /// <summary>
    /// The rotation angles of one direction: 0.01 rev, 0.02 rev, … up to the largest multiple of 0.01 rev below
    /// <paramref name="target"/>, then <paramref name="target"/> itself, then back through the same angles to 0.
    /// Negative for <paramref name="sign"/> −1.
    /// </summary>
    static IReadOnlyList<Angle> StepsInDirection(Angle target, int sign)
    {
        var below = Enumerable.Range(1, int.MaxValue)
            .Select(i => Step * i)
            .TakeWhile(angle => angle.Revolutions < target.Revolutions - 1e-9)
            .ToList();
        List<Angle> outward = [.. below, target];
        List<Angle> back = [.. Enumerable.Reverse(below), Angle.Zero];

        return [.. outward.Concat(back).Select(angle => angle * sign)];
    }

    static Motion StandingStillRotated(Vector3 axis, Angle angle) =>
        Motion.StandingStill with
        {
            Lean = new Transform(Motion.StandingStill.Lean.Xyz, Q.FromAxisAngle(axis, angle)),
        };

    public record AxisInput(TestId Id, Vector3 Axis)
    {
        public override string ToString() => Id;
    }

    public static TheoryData<AxisInput> DataFor_GivenMeasuredBudget_WhenSteppingTheLeanAboutAnAxisOnEcho_ThenEveryGoalIsKeptAndCovered() =>
        new()
        {
            new(Id: "roll", Axis: Vector3.UnitX),
            new(Id: "pitch", Axis: Vector3.UnitY),
            new(Id: "yaw", Axis: Vector3.UnitZ),
        };

    [Theory]
    [MemberData(nameof(DataFor_GivenMeasuredBudget_WhenSteppingTheLeanAboutAnAxisOnEcho_ThenEveryGoalIsKeptAndCovered))]
    public void GivenMeasuredBudget_WhenSteppingTheLeanAboutAnAxisOnEcho_ThenEveryGoalIsKeptAndCovered(AxisInput input)
    {
        // Given
        FakeTimeProvider clock = new();
        var structure = MaydayTestObjectMother.CreateEchoStructureWithDefaultMap();
        MaydayTestObjectMother.StandAtFootprints(structure, Motion.StandingStill);
        var planner = MaydayTestObjectMother.CreatePlannerWithDefaultMap(structure, clock, Budget);
        var ticks = new WalkingGoalRenewer(planner, clock);
        var angles = StepsInDirection(TargetRotation, sign: 1).Concat(StepsInDirection(TargetRotation, sign: -1));

        foreach (var angle in angles)
        {
            var goal = clock.ScheduleIn(StandingStillRotated(input.Axis, angle), StepMoveDuration);

            // When
            // The planner is ticked through the step and its settle time, as its loop would.
            planner.Goal = goal;
            var goalRead = planner.Goal.IfNone(() => throw new InvalidOperationException("No goal."));
            ticks.TickFor(StepMoveDuration + StepSettleTime);

            // Then
            Assert.Same(goal, goalRead);
            var uncovered = ReachSweep.UncoveredLegs(goalRead.Target);
            Assert.True(
                uncovered.Count == 0,
                $"{input.Id} {angle.Revolutions:F4} rev: {string.Join(", ", uncovered)} uncovered");
        }
    }

    [ManualRobotFact]
    public void GivenStandingRobot_WhenRollingStepByStep_ThenBodyRollsBothWays() =>
        StepTheLeanOnTheRobot(
            Vector3.UnitX,
            motion: "Rolling",
            positiveQuestion: $"Did the left side of the body rise, up to about {TargetRotationText}?",
            negativeQuestion: $"Did the right side of the body rise, up to about {TargetRotationText}?");

    [ManualRobotFact]
    public void GivenStandingRobot_WhenPitchingStepByStep_ThenBodyPitchesBothWays() =>
        StepTheLeanOnTheRobot(
            Vector3.UnitY,
            motion: "Pitching",
            positiveQuestion: $"Did the front of the body dip, up to about {TargetRotationText}?",
            negativeQuestion: $"Did the front of the body rise, up to about {TargetRotationText}?");

    [ManualRobotFact]
    public void GivenStandingRobot_WhenYawingStepByStep_ThenBodyTurnsBothWays() =>
        StepTheLeanOnTheRobot(
            Vector3.UnitZ,
            motion: "Yawing",
            positiveQuestion: $"Did the body turn left (anticlockwise seen from above), up to about {TargetRotationText}?",
            negativeQuestion: $"Did the body turn right (clockwise seen from above), up to about {TargetRotationText}?");

    void StepTheLeanOnTheRobot(Vector3 axis, string motion, string positiveQuestion, string negativeQuestion)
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
            structure, TimeProvider, Budget, new FailFastFatalErrorHandler());
        var standUpSitDown = new StandUpSitDown(
            new DefaultMaydayDirectMotionCommander(structure, planner), planner, TimeProvider);

        // A failed assertion or an unanswered prompt still sits the robot down and stops tracking before the joints
        // are released.
        try
        {
            // As sway stands up: every foot through the air over its footprint, then the planner raises the body over
            // feet that stay put. It returns once the body stands, so no step is sent before the planner ticks.
            _human.Tell("Standing up. The planner first works out where each leg can reach, about 12 s.");
            planner.Start(trackingCts.Token);
            standUpSitDown.StandUp(trackingCts.Token);

            _human.Confirm(
                "Is Mayday standing still on all six feet, body level, about 0.12 m above the floor?",
                "Precondition: Mayday did not stand still and level.");

            foreach (var (sign, question) in new[] { (1, positiveQuestion), (-1, negativeQuestion) })
            {
                // When
                foreach (var angle in StepsInDirection(TargetRotation, sign))
                {
                    // The window stays open while the robot moves and shows where it is.
                    _human.Tell($"{motion} to {angle.Revolutions:+0.00;-0.00;0.00} rev.");
                    planner.Goal = TimeProvider.ScheduleIn(StandingStillRotated(axis, angle), StepMoveDuration);
                    Thread.Sleep(StepMoveDuration + StepSettleTime);
                }

                // Then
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

    // Lowers the body over feet that stay put, then moves the legs through the air to sitting. A failure is written
    // out rather than thrown, so it does not hide the test's own failure; the robot then stays where it is.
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
}
