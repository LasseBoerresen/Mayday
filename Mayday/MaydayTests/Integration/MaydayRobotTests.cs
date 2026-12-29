using Generic.Terminals;
using JetBrains.Annotations;
using LanguageExt;
using Mayday.Behaviors;
using Mayday.Behaviors.Internal;
using Mayday.Domain.MotionPlanning;
using Mayday.Robots;
using Mayday.Robots.Base;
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
            new DefaultMaydayDirectMotionCommander(structure, planner),
            cts.Token,
            clock,
            new RecordingFatalErrorHandler());
        var may = new MaydayRobot(sway, cts);
        var startTask = Task.Run(may.Start);
        // The stand-up sets its two standing goals, at the rise width and then at the default; sway's own goals lean
        // elsewhere.
        await WaitUntil(
            () => planner.Goal.Exists(g =>
                g.Target != Motion.StandingStill
                && g.Target != Motion.StandingStill with { StanceRadius = StandUpSitDown.RiseStanceRadius }),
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

    // Only guard against a hung test. A sway renewal takes 0.25 s; standing up takes about 8 s once the planner has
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
