using System.Globalization;
using JetBrains.Annotations;
using LanguageExt;
using Mayday.Behaviors;
using Mayday.Domain;
using Mayday.Domain.MotionPlanning;
using MaydayTests.Integration.Behaviors.Base;
using MaydayTests.Integration.Domain.MotionPlanning.Base;
using RobotDomain.Geometry;
using RobotDomain.Time;
using TestSupport;
using UnitsNet;
using Xunit;
using Length = UnitsNet.Length;
using MaydayTestObjectMother = MaydayTests.Integration.Domain.Base.TestObjectMother;

namespace MaydayTests.Integration.Behaviors;

/// <summary>Drives a sitting echo robot by keys through its real planner, on a simulated clock.</summary>
[TestSubject(typeof(KeyboardBehaviorController))]
public class KeyboardBehaviorControllerTests : IDisposable
{
    readonly CancellationTokenSource _cts = new();
    readonly SimulatedClock _clock = new();
    readonly TestKeyboard _keyboard = new();
    readonly TestScreen _screen = new();
    readonly PlannerTickedByTheClock _planner;
    readonly KeyboardBehaviorController _controller;
    Task _startTask = Task.CompletedTask;

    public KeyboardBehaviorControllerTests()
    {
        var structure = MaydayTestObjectMother.CreateEchoStructureWithDefaultMap();
        structure.SetPostureForAllLegs(Timed<MaydayLegPosture>.Passed(MaydayLegPosture.Sitting));
        _planner = new PlannerTickedByTheClock(
            MaydayTestObjectMother.CreatePlannerWithDefaultMap(structure, _clock), _clock);
        _controller = new KeyboardBehaviorController(
            _planner, _keyboard, _screen, _cts.Token, _clock, new RecordingFatalErrorHandler());
    }

    // Ends a loop a failed test left running.
    public void Dispose()
    {
        _cts.Cancel();
        _clock.RunFor(KeyboardBehaviorController.RenewalInterval);
        _cts.Dispose();
    }

    [Fact]
    public async Task GivenSitting_WhenStartedAndWalkForwardPressedTwice_ThenStandsUpWalksForwardUntilSpaceIsPressed()
    {
        // Given
        _startTask = Task.Run(_controller.Start);
        await RunUntil(() => IsAtHeightOf(Motion.StandingStill));

        // When
        _keyboard.Press(ConsoleKey.W, ConsoleKey.W);
        await RunUntil(() => _planner.Status.Pose.Xyz.X > Length.FromMeters(0.05));
        var walkingTwist = _planner.Goal.Map(g => g.Target.Twist).IfNone(Twist.Zero);
        var timedOut = _planner.Status.TimedOut;
        var shownWalking = ShownForward();
        _keyboard.Press(ConsoleKey.Spacebar);
        await RunUntil(() => !IsWalking && ShownForward().Now.Equals(Speed.Zero, Speed.Zero));

        // Then
        Assert.Equal(0.02, walkingTwist.Xyz.X.MetersPerSecond, 1e-9);
        Assert.False(timedOut);
        Assert.Equal(walkingTwist.Xyz.X, shownWalking.Wanted);
        Assert.InRange(shownWalking.Now, Speed.FromMetersPerSecond(0.005), shownWalking.Wanted);
        Assert.Equal(Speed.Zero, ShownForward().Wanted);
        Assert.True(IsAtHeightOf(Motion.StandingStill));
        Assert.False(_startTask.IsCompleted);
    }

    [Fact]
    public async Task GivenStanding_WhenQuitIsPressedThenOtherKeys_ThenIgnoresThemSitsDownAndReturnsWithThePlannerIdle()
    {
        // Given
        _startTask = Task.Run(_controller.Start);
        await RunUntil(() => IsAtHeightOf(Motion.StandingStill));

        // When
        _keyboard.Press(KeyboardBehaviorController.QuitKey, ConsoleKey.G, ConsoleKey.W);
        await RunUntil(() => _startTask.IsCompleted);
        await _startTask;

        // Then
        Assert.True(IsAtHeightOf(Motion.Sitting));
        Assert.True(_planner.Goal.IsNone);
        Assert.True(_planner.Status.IsIdle);
        Assert.False(_cts.IsCancellationRequested);
    }

    [Fact]
    public async Task GivenWalking_WhenStopAsync_ThenStopsWithoutSittingAndSetsNoGoalAfter()
    {
        // Given
        _keyboard.Press(ConsoleKey.W);
        _startTask = Task.Run(_controller.Start);
        await RunUntil(() => IsWalking);

        // When
        await _controller.StopAsync(CancellationToken.None).WaitAsync(MaxWait);
        _keyboard.Press(ConsoleKey.W);
        await RunUntil(() => _startTask.IsCompleted);

        // Then
        Assert.True(_planner.Goal.IsNone);
        Assert.True(_planner.Status.IsIdle);
        Assert.False(IsAtHeightOf(Motion.Sitting));
    }

    // The speeds in the line "  forward   0.020   0.015 m/s".
    (Speed Wanted, Speed Now) ShownForward()
    {
        var line = _screen.Lines.Single(l => l.StartsWith("  forward"));
        var parts = line.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        return (SpeedOf(parts[1]), SpeedOf(parts[2]));

        static Speed SpeedOf(string metersPerSecond) =>
            Speed.FromMetersPerSecond(double.Parse(metersPerSecond, CultureInfo.InvariantCulture));
    }

    bool IsWalking => _planner.Status.AchievedTwist.Xyz.X.Abs() > Speed.Zero;

    bool IsAtHeightOf(Motion motion) =>
        _planner.Status.AppliedLean.Exists(
            lean => (lean.Xyz.Z - motion.Lean.Xyz.Z).Abs() <= Length.FromMeters(0.001));

    // Only guards against a hung test: the planner first works out the legs' regions, which takes about 2 s.
    static readonly TimeSpan MaxWait = TimeSpan.FromMinutes(1);

    // The clock stands still until the test runs it, one renewal at a time, each time until the behavior has followed.
    async Task RunUntil(Func<bool> condition)
    {
        var deadline = DateTime.UtcNow + MaxWait;
        while (!condition())
        {
            var renewals = _keyboard.TimesReadEmpty;
            _clock.RunFor(KeyboardBehaviorController.RenewalInterval);
            while (_keyboard.TimesReadEmpty == renewals && !_startTask.IsCompleted)
            {
                Assert.True(DateTime.UtcNow < deadline, $"The behavior stopped following the clock: {_planner.Status}");
                await Task.Delay(TimeSpan.FromMilliseconds(1));
            }
        }
    }
}
