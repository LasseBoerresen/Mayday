using Dynamixel;
using JetBrains.Annotations;
using Microsoft.Extensions.Time.Testing;
using LanguageExt;
using Mayday.Behaviors;
using Mayday.Behaviors.Internal;
using Mayday.Domain;
using Mayday.Domain.MotionPlanning;
using MaydayTests.Integration.Domain.MotionPlanning.Base;
using RobotDomain.Time;
using TestSupport;
using Xunit;
using MaydayTestObjectMother = MaydayTests.Integration.Domain.Base.TestObjectMother;

namespace MaydayTests.Integration.Behaviors;

/// <summary>
/// Lets the real Mayday sway through the planner, moving its body every 5 s to a random lean anywhere within the
/// measured reach budget, a random body pose near where it started and a random stance width near the default, so it
/// steps, and asks the person watching whether it did. Its echo twin in the gate sets the same kind of leans and checks
/// the planner keeps them and every leg can reach its footprint; WalkingPropertyTests sways with twist and width on
/// echo.
/// </summary>
[TestSubject(typeof(SwayBehaviorController))]
public class SwayBehaviorManualTests
{
    static readonly TimeProvider TimeProvider = TimeProvider.System;
    static readonly TimeSpan MoveDuration = TimeSpan.FromSeconds(2);
    static readonly TimeSpan SettleTime = TimeSpan.FromSeconds(1);
    static readonly TimeSpan SwayDuration = TimeSpan.FromSeconds(60);
    // The controller renews its goal every 0.25 s; stopping waits for its current wait to end.
    static readonly TimeSpan SwayStopTimeout = TimeSpan.FromSeconds(5);
    static readonly TimeSpan TrackingStopTime = TimeSpan.FromSeconds(1);
    static readonly HumanVerifier Human = new(new ConsoleWindowHumanPrompt(timeout: TimeSpan.FromMinutes(10)));

    [Fact]
    public void GivenMeasuredBudget_WhenSettingTwoHundredSwayTargetsOnEcho_ThenEveryGoalIsKeptAndCovered()
    {
        // Given
        FakeTimeProvider clock = new();
        var structure = MaydayTestObjectMother.CreateEchoStructureWithDefaultMap();
        MaydayTestObjectMother.StandAtFootprints(structure, Motion.StandingStill);
        var planner = MaydayTestObjectMother.CreatePlannerWithDefaultMap(structure, clock);
        var ticks = new WalkingGoalRenewer(planner, clock);
        var random = new Random(111);

        for (var step = 0; step < 200; step++)
        {
            var goal = clock.ScheduleIn(
                Motion.StandingStill with { Lean = SwayStep.RandomTarget(random, ReachBudget.Measured) },
                MoveDuration);

            // When
            // The planner is ticked through one sway period, as its loop would.
            planner.Goal = goal;
            var goalRead = planner.Goal.IfNone(() => throw new InvalidOperationException("No goal."));
            ticks.TickFor(MoveDuration);

            // Then
            Assert.Same(goal, goalRead);
            var uncovered = ReachSweep.UncoveredLegs(goalRead.Target);
            Assert.True(uncovered.Count == 0, $"Step {step}: {string.Join(", ", uncovered)} uncovered");
        }
    }

    [ManualRobotFact]
    public void GivenSittingRobot_WhenSwayingForAMinute_ThenBodyShiftsTiltsTurnsAndStepsAroundWhereItStarted()
    {
        // Given
        using CancellationTokenSource jointsCts = new();
        using CancellationTokenSource swayCts = new();
        using var jointFactory = DynamixelJointFactory
            .Create(JointLimits.Defaults.SpeedMax, jointsCts, TimeProvider, new FailFastFatalErrorHandler())
            .RunUnsafe();
        var structure = new MaydayStructureFactory(
                new MaydayLegFactory(jointFactory, MaydayTestObjectMother.DefaultLegPostureByPositionMap))
            .CreateDefault();
        var planner = MaydayTestObjectMother.CreatePlannerWithDefaultMap(
            structure, TimeProvider, fatalErrorHandler: new FailFastFatalErrorHandler());
        var controller = new SwayBehaviorController(
            planner,
            new DefaultMaydayDirectMotionCommander(structure, planner),
            swayCts.Token,
            TimeProvider,
            new FailFastFatalErrorHandler());
        Task? swaying = null;

        // A failed assertion or an unanswered prompt still stops the sway and sits the robot down before the joints
        // are released.
        try
        {
            Assert.True(
                Human.Confirms("Is Mayday sitting, with at least 30 cm of clear space around it?"),
                "Precondition: Mayday was not sitting with clear space around it.");

            // When
            // The controller stands up, then sways toward a new target every 5 s until cancelled.
            Human.Tell($"Standing up, then swaying for {SwayDuration.TotalSeconds:0} s.");
            swaying = Task.Run(controller.Start);
            Thread.Sleep(SwayDuration);
            swayCts.Cancel();
            swaying.Wait(SwayStopTimeout);
            Human.Tell("Done. Sitting down.");

            // Then
            Assert.True(
                Human.Confirms("Did the body keep moving, shifting up to about 3 cm and tilting and turning up to about 0.03 rev, in changing directions?"),
                "The person watching did not see the body shift, tilt and turn.");
            Assert.True(
                Human.Confirms("Did each leg step about once every 5 s, never two neighbours at once, while the stance widened and narrowed by about 1 cm?"),
                "The person watching did not see the legs step while the stance changed.");
            Assert.True(
                Human.Confirms("Did it stay where it stood up, its feet stepping around their spots and its body never more than about 7 cm or 0.05 rev from where it started, never walking off to one side?"),
                "The person watching did not see the robot stay where it stood up.");
        }
        finally
        {
            swayCts.Cancel();
            swaying?.Wait(SwayStopTimeout);
            Thread.Sleep(TrackingStopTime);
            structure.SetPostureForAllLegs(TimeProvider.ScheduleIn(MaydayLegPosture.Sitting, MoveDuration));
            Thread.Sleep(MoveDuration + SettleTime);
            jointsCts.Cancel();
        }
    }
}
