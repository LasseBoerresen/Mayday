using Generic.Terminals;
using JetBrains.Annotations;
using LanguageExt;
using Mayday.Behaviors;
using Mayday.Behaviors.Internal;
using Mayday.Domain;
using Mayday.Domain.MotionPlanning;
using Mayday.Robots;
using Mayday.Robots.Base;
using MaydayTests.Integration.Behaviors.Base;
using MaydayTests.Integration.Domain.MotionPlanning.Base;
using MaydayTests.Integration.Robots;
using MaydayTests.Integration.Robots.Base;
using TestSupport;
using Xunit;
using MaydayTestObjectMother = MaydayTests.Integration.Domain.Base.TestObjectMother;

namespace MaydayTests.Integration;

[TestSubject(typeof(MaydayRobot))]
public class MaydayRobotTests
{
    static readonly Terminal Terminal = new TestTerminal([]);
    static readonly TimeProvider TimeProvider = TimeProvider.System;
    
    [PhysicalRobotFact]
    async Task GivenMayWithTerminalPostureBehaviorController_WhenStartThenSleepThenStop_ThenSucceeds()
    {
        // Given
        var may = TestObjectMother.MaydayRobotFactory
            .CreateWithTerminalPostureBehaviorController(Terminal, TimeProvider)
            .RunUnsafe();

        // When
        _ = Task.Run(may.Start);
        
        Thread.Sleep(TimeSpan.FromSeconds(0.5));

        await may.StopAsync(TimeSpan.FromSeconds(2));

        // Then
        // Succeeds
    }
    
    [PhysicalRobotFact]
    async Task GivenMayWithBabyLegsBehaviorController_WhenStartThenSleepThenStop_ThenSucceeds()
    {
        // Given
        var may = TestObjectMother.MaydayRobotFactory
            .CreateWithBabyLegsBehaviorController(TimeProvider)
            .RunUnsafe();

        // When
        _ = Task.Run(may.Start);
        
        Thread.Sleep(TimeSpan.FromSeconds(0.5));

        await may.StopAsync(TimeSpan.FromSeconds(2));

        // Then
        // Succeeds
    }
    
    [PhysicalRobotFact]
    async Task GivenMayWithSwayBehavior_WhenStartThenSleepThenStop_ThenSucceeds()
    {
        // Given
        var may = TestObjectMother.MaydayRobotFactory
            .CreateWithSwayBehavior(TimeProvider)
            .RunUnsafe();

        // When
        _ = Task.Run(may.Start);
        
        Thread.Sleep(TimeSpan.FromSeconds(0.5));

        await may.StopAsync(TimeSpan.FromSeconds(2));

        // Then
        // Succeeds
    }

    [Fact]
    public async Task GivenEchoSwayRobotAfterWakeUp_WhenStopAsync_ThenCompletesWithinASecondWithoutAGoalAndCancelsTheLoops()
    {
        // Given
        CancellationTokenSource cts = new();
        var structure = MaydayTestObjectMother.CreateEchoStructureWithDefaultMap();
        SimulatedClock clock = new();
        var planner = new PlannerTickedByTheClock(
            MaydayTestObjectMother.CreatePlannerWithDefaultMap(structure, clock), clock);
        var sway = new SwayBehaviorController(
            planner,
            cts.Token,
            clock,
            new RecordingFatalErrorHandler());
        var may = new MaydayRobot(sway, cts);
        var startTask = Task.Run(may.Start);
        // The clock stands still until the test runs it, as the scheduler sway runs on waits without a timer.
        // Sway's own goals lean elsewhere than its standing goal.
        await WaitUntil(
            () =>
            {
                clock.RunFor(SwayGoals.RenewalInterval);
                return planner.Goal.Exists(g => g.Target != Motion.StandingStill);
            },
            StandUpMaxWait);

        // When
        // Timed on the simulated clock, which runs only while the stop waits for the planner to land its feet.
        var stopRequested = clock.GetUtcNow();
        await may.StopAsync(TimeSpan.FromSeconds(2));
        var stopTook = clock.GetUtcNow() - stopRequested;

        // Then
        Assert.True(stopTook < TimeSpan.FromSeconds(1), $"StopAsync took {stopTook}.");
        Assert.True(planner.Goal.IsNone);
        Assert.True(cts.IsCancellationRequested);
        // The sway loop sees its cancelled token at the end of its 0.25 s renewal.
        clock.RunFor(SwayGoals.RenewalInterval);
        await startTask.WaitAsync(MaxWait);
    }

    [Fact]
    public async Task GivenKeyboardRobotFromTheFactoryOnEchoJoints_WhenStartedAndStopped_ThenItFollowedTheKeyAndEnds()
    {
        // Given
        CancellationTokenSource cts = new();
        TestKeyboard keyboard = new(ConsoleKey.W);
        TestScreen screen = new();
        RecordingFatalErrorHandler errors = new();
        var may = new MaydayRobotFactory(
                MaydayTestObjectMother.DefaultLegPostureByPositionMap,
                MaydayTestObjectMother.DefaultMapRegionsRepo,
                errors)
            .CreateWithKeyboardBehavior(
                Eff<EchoJointFactory>.Pure(new EchoJointFactory()), cts, keyboard, screen, TimeProvider)
            .RunUnsafe();

        // When
        var startTask = Task.Run(may.Start);
        await WaitUntil(() => keyboard.TimesReadEmpty > 1, StandUpMaxWait);
        await may.StopAsync(TimeSpan.FromSeconds(2));
        await startTask.WaitAsync(MaxWait);

        // Then
        Assert.Contains(screen.Lines, l => l.StartsWith("  forward") && l.Contains("0.010"));
        Assert.True(cts.IsCancellationRequested);
        Assert.Empty(errors.Exceptions);
    }

    // Only guard against a hung test. A sway renewal takes 0.25 s; standing up takes about 5 s once the planner has
    // worked out the legs' regions, which takes about 2 s.
    static readonly TimeSpan MaxWait = TimeSpan.FromSeconds(10);
    static readonly TimeSpan StandUpMaxWait = TimeSpan.FromMinutes(1);

    static async Task WaitUntil(Func<bool> condition, TimeSpan timeout)
    {
        var deadline = DateTime.UtcNow + timeout;
        while (!condition())
        {
            Assert.True(DateTime.UtcNow < deadline, "The condition did not become true in time.");
            await Task.Delay(TimeSpan.FromMilliseconds(10));
        }
    }
}
