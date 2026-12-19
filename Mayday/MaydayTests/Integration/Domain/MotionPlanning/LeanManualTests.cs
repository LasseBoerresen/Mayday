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
using MaydayTestObjectMother = MaydayTests.Integration.Domain.Base.TestObjectMother;

namespace MaydayTests.Integration.Domain.MotionPlanning;

/// <summary>
/// Tilts and turns the real Mayday's body about one axis at a time, in 0.01 rev steps up to 0.03 rev and back, through
/// the planner with the measured reach budget, and asks the person watching whether it moved as expected. Each axis
/// has an echo twin in the gate that sets the same goals and checks the planner keeps them and every leg can reach its
/// footprint.
/// </summary>
[TestSubject(typeof(TrackingMaydayMotionPlanner))]
public class LeanManualTests
{
    static readonly TimeProvider TimeProvider = TimeProvider.System;
    // Standing up and sitting down keep the pace of the other manual tests.
    static readonly TimeSpan MoveDuration = TimeSpan.FromSeconds(2);
    static readonly TimeSpan SettleTime = TimeSpan.FromSeconds(1);
    // Each rotation step takes a third of that.
    static readonly TimeSpan StepMoveDuration = MoveDuration / 3;
    static readonly TimeSpan StepSettleTime = SettleTime / 3;
    static readonly TimeSpan TrackingStopTime = TimeSpan.FromSeconds(1);
    // The planner works out where each leg can put its foot before its first tick, which takes about 12 s.
    static readonly TimeSpan FirstTickTimeout = TimeSpan.FromMinutes(1);
    static readonly HumanVerifier Human = new(new ConsoleWindowHumanPrompt(timeout: TimeSpan.FromMinutes(10)));

    static readonly Angle Step = Angle.FromRevolutions(0.01);
    // Within the measured budget (R0 = 0.033 rev), so the planner never clamps a step; the echo twin checks it.
    static readonly Angle TargetRotation = Angle.FromRevolutions(0.03);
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

    static void StepTheLeanOnTheRobot(Vector3 axis, string motion, string positiveQuestion, string negativeQuestion)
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
        var directMotionCommander = new DefaultMaydayDirectMotionCommander(structure, planner);

        // A failed assertion or an unanswered prompt still stops tracking and sits the robot down before the joints
        // are released.
        try
        {
            // As sway wakes up: the fixed standing joint angles, then every tip on its footprint, where the planner
            // takes over.
            Human.Tell("Standing up.");
            MoveAndSettle(() => directMotionCommander.SetPosture(
                TimeProvider.ScheduleIn(MaydayLegPosture.StandingWide, MoveDuration)));
            MoveAndSettle(() => directMotionCommander.SetTipPositionsForLegs(
                TimeProvider.ScheduleIn(Stance.GetTipPositionsInThoraxFrameFor(Motion.StandingStill), MoveDuration)));
            planner.Start(trackingCts.Token);
            MoveAndSettle(() => planner.Goal = TimeProvider.ScheduleIn(Motion.StandingStill, MoveDuration));
            // Until its first tick the planner moves nothing, so steps sent before it would pass unseen, and the robot
            // would only go to the last of them.
            Human.Tell("Waiting for the planner to work out where each leg can reach.");
            Assert.True(
                SpinWait.SpinUntil(() => planner.Status.AppliedLean.IsSome, FirstTickTimeout),
                $"The planner did not tick within {FirstTickTimeout}.");

            Assert.True(
                Human.Confirms("Is Mayday standing still on all six feet, body level, about 8 cm above the floor?"),
                "Precondition: Mayday did not stand still and level.");

            foreach (var (sign, question) in new[] { (1, positiveQuestion), (-1, negativeQuestion) })
            {
                // When
                foreach (var angle in StepsInDirection(TargetRotation, sign))
                {
                    // The window stays open while the robot moves and shows where it is.
                    Human.Tell($"{motion} to {angle.Revolutions:+0.00;-0.00;0.00} rev.");
                    planner.Goal = TimeProvider.ScheduleIn(StandingStillRotated(axis, angle), StepMoveDuration);
                    Thread.Sleep(StepMoveDuration + StepSettleTime);
                }

                // Then
                Assert.True(Human.Confirms(question), $"The person watching did not see: {question}");
            }

            Human.Tell("Done. Sitting down.");
        }
        finally
        {
            trackingCts.Cancel();
            Thread.Sleep(TrackingStopTime);
            MoveAndSettle(() => structure.SetPostureForAllLegs(
                TimeProvider.ScheduleIn(MaydayLegPosture.Sitting, MoveDuration)));
            jointsCts.Cancel();
        }
    }

    static void MoveAndSettle(Action move)
    {
        move();
        Thread.Sleep(MoveDuration + SettleTime);
    }
}
