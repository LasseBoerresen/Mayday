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
using Xunit.Abstractions;
using MaydayTestObjectMother = MaydayTests.Integration.Domain.Base.TestObjectMother;

namespace MaydayTests.Integration.Behaviors;

/// <summary>
/// Lets the real Mayday sway through the planner, moving its body every 5 s to a random lean anywhere within the
/// measured reach budget, a random body pose near where it started and a random stance width near the default, so it
/// steps, and asks the person watching whether it did. Its echo twin in the gate sets the same kind of leans and checks
/// the planner keeps them and every leg can reach its footprint; SwayWalkingPropertyTests sways with twist and width on
/// echo.
/// </summary>
[TestSubject(typeof(SwayBehaviorController))]
public class SwayBehaviorManualTests(ITestOutputHelper output)
{
    static readonly TimeProvider TimeProvider = TimeProvider.System;
    static readonly TimeSpan MoveDuration = TimeSpan.FromSeconds(2);
    static readonly TimeSpan SwayDuration = TimeSpan.FromSeconds(60);
    // The controller renews its goal every 0.25 s; stopping waits for its current wait to end.
    static readonly TimeSpan SwayStopTimeout = TimeSpan.FromSeconds(5);
    static readonly TimeSpan TrackingStopTime = TimeSpan.FromSeconds(1);
    // One window for every test in the class; each test's verifier writes the answers to that test's output.
    static readonly ConsoleWindowHumanPrompt Prompt = new(timeout: TimeSpan.FromMinutes(10));
    readonly HumanVerifier _human = new(Prompt, output);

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
        var standUpSitDown = new StandUpSitDown(
            new DefaultMaydayDirectMotionCommander(structure, planner), planner, TimeProvider);
        Task? swaying = null;

        // A failed assertion or an unanswered prompt still stops the sway, sits the robot down and stops tracking
        // before the joints are released.
        try
        {
            _human.Confirm(
                "Is Mayday sitting, with at least 30 cm of clear space around it?",
                "Precondition: Mayday was not sitting with clear space around it.");

            // When
            // The controller stands up, then sways toward a new target every 5 s until stopped. Stopping keeps the
            // planner ticking, so it can lower the body when the robot sits down.
            _human.Tell($"Standing up, then swaying, for {SwayDuration.TotalSeconds:0} s in all.");
            swaying = Task.Run(controller.Start);
            Thread.Sleep(SwayDuration);
            controller.StopAsync(CancellationToken.None).Wait(SwayStopTimeout);
            swaying.Wait(SwayStopTimeout);
            _human.Tell("Done. Sitting down.");

            // Then
            _human.Confirm(
                "Did the body keep moving, shifting up to about 0.016 m and tilting and turning up to about 0.025 rev, in changing directions?",
                "The person watching did not see the body shift, tilt and turn.");
            _human.Confirm(
                "Did each leg step about once every 5 s, never two neighbours at once, while the stance widened by up to about 0.01 m and narrowed by up to about 0.005 m?",
                "The person watching did not see the legs step while the stance changed.");
            _human.Confirm(
                "Did it stay where it stood up, its feet stepping around their spots and its body never more than about 0.05 m or 0.05 rev from where it started, never walking off to one side?",
                "The person watching did not see the robot stay where it stood up.");
        }
        finally
        {
            controller.StopAsync(CancellationToken.None).Wait(SwayStopTimeout);
            // A stand-up that failed has faulted Start; the robot still sits down.
            try
            {
                swaying?.Wait(SwayStopTimeout);
            }
            catch (AggregateException exception)
            {
                Console.WriteLine($"Swaying failed: {exception.InnerException?.Message}");
            }

            SitDown(standUpSitDown);
            swayCts.Cancel();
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
