using System.Globalization;
using System.Text.RegularExpressions;
using Generic.Terminals;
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
    public async Task GivenWalkingForward_WhenTimePasses_ThenTheForwardArrowBlinksOnceASecond()
    {
        // Given
        _keyboard.Press(ConsoleKey.W);
        _startTask = Task.Run(_controller.Start);
        await RunUntil(() => IsWalking);

        // When
        var shownBefore = _screen.History.Count;
        await RunUntil(() => _screen.History.Count >= shownBefore + 30);
        var arrows = _screen.History.Skip(shownBefore).Take(30).Select(shown => shown.Lines[2].PadRight(80)[20]).ToList();

        // Then: on and off for half a second each, wherever in that the first one was seen.
        var sinceTheFirstChange = arrows.SkipWhile(a => a == arrows[0]).ToList();
        Assert.InRange(sinceTheFirstChange.Count, 25, 29);
        var other = arrows[0] == '^' ? ' ' : '^';
        Assert.All(
            sinceTheFirstChange.Select((a, i) => (a, i)),
            x => Assert.Equal(x.i / 5 % 2 == 0 ? other : arrows[0], x.a));
    }

    // A held key repeats its press.
    [Theory]
    [InlineData(false, "##..##......")]
    [InlineData(true, "##..##..##..")]
    public async Task GivenStanding_WhenAKeyIsPressed_ThenItsNameBlinksTwiceOrForAsLongAsItIsHeld(
        bool isHeld, string expected)
    {
        // Given
        _startTask = Task.Run(_controller.Start);
        await RunUntil(() => IsAtHeightOf(Motion.StandingStill));
        await RunUntil(() => _screen.History.Last().Highlights.Count == 0);

        // When
        var shownBefore = _screen.History.Count;
        _keyboard.Press(ConsoleKey.Spacebar);
        await RunUntil(() =>
        {
            if (isHeld)
                _keyboard.Press(ConsoleKey.Spacebar);
            return _screen.History.Count >= shownBefore + 14;
        });

        // Then: filled for two renewals, 0.2 s, plain for two, and so on.
        var filled = _screen.History.Skip(shownBefore)
            .Select(shown => shown.Highlights.Any(h => h.Style == HighlightStyle.Filled))
            .SkipWhile(isFilled => !isFilled)
            .Take(12);
        Assert.Equal(expected, string.Concat(filled.Select(isFilled => isFilled ? '#' : '.')));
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

    // The speeds beside the forward arrow, "0.015 / 0.020 m/s", or, negative, beside the backward one. No number beside
    // either is standing still.
    (Speed Wanted, Speed Now) ShownForward()
    {
        var (wanted, now) = Beside(line: 2);
        var (wantedBack, nowBack) = Beside(line: 13);
        return (wanted - wantedBack, now - nowBack);

        (Speed Wanted, Speed Now) Beside(int line)
        {
            var numbers = Regex.Match(_screen.Lines[line], @"(-?\d\.\d{3}) / (\d\.\d{3}) m/s");
            return numbers.Success
                ? (SpeedOf(numbers.Groups[2].Value), SpeedOf(numbers.Groups[1].Value))
                : (Speed.Zero, Speed.Zero);
        }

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
