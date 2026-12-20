using JetBrains.Annotations;
using LanguageExt;
using Mayday.Behaviors;
using Mayday.Behaviors.Internal;
using Mayday.Domain;
using Mayday.Domain.MotionPlanning;
using Moq;
using RobotDomain.Geometry;
using RobotDomain.Structures;
using RobotDomain.Time;
using TestSupport;
using UnitsNet;
using Xunit;
using Length = UnitsNet.Length;
using MaydayTestObjectMother = MaydayTests.Integration.Domain.Base.TestObjectMother;

namespace MaydayTests.Integration.Behaviors;

// Its renewal test times the goals on the real clock, so it runs without parallel tests (WallClockCollection).
[Collection(nameof(WallClockCollection))]
[TestSubject(typeof(SwayBehaviorController))]
public class SwayBehaviorControllerTests
{
    [Fact]
    public void GivenCancelledToken_WhenStart_ThenWakesUpOntoItsFootprintsAndSetsNoGoal()
    {
        // Given
        using CancellationTokenSource cts = new();
        cts.Cancel();
        var structure = MaydayTestObjectMother.CreateEchoStructureWithDefaultMap();
        var planner = MaydayTestObjectMother.CreatePlannerWithDefaultMap(structure, TimeProvider.System);
        var controller = new SwayBehaviorController(
            planner,
            new DefaultMaydayDirectMotionCommander(structure, planner),
            cts.Token,
            TimeProvider.System,
            new RecordingFatalErrorHandler());

        // When
        controller.Start();

        // Then
        AssertTipsOnFootprints(structure);
        Assert.True(planner.Goal.IsNone);
    }

    [Fact]
    public void GivenCancelledToken_WhenStart_ThenStartsThePlannerBeforeWakingUp()
    {
        // Given
        // The planner works out the legs' regions, which takes seconds, while the robot wakes up.
        using CancellationTokenSource cts = new();
        cts.Cancel();
        List<string> calls = [];
        var planner = new Mock<MaydayMotionPlanner>();
        planner.Setup(p => p.Start(It.IsAny<CancellationToken>())).Callback(() => calls.Add("planner starts"));
        var commander = new Mock<MaydayDirectMotionCommander>();
        commander.Setup(c => c.SetPosture(It.IsAny<Timed<MaydayLegPosture>>()))
            .Callback(() => calls.Add("legs move"));
        var controller = new SwayBehaviorController(
            planner.Object, commander.Object, cts.Token, TimeProvider.System, new RecordingFatalErrorHandler());

        // When
        controller.Start();

        // Then
        Assert.Equal(["planner starts", "legs move", "legs move"], calls);
    }

    [Fact]
    public async Task GivenStopBeforeStart_WhenStart_ThenWakesUpAndReturnsWithoutSettingAGoal()
    {
        // Given
        var structure = MaydayTestObjectMother.CreateEchoStructureWithDefaultMap();
        var planner = new Mock<MaydayMotionPlanner>();
        planner.Setup(p => p.Status).Returns(MaydayPlannerStatus.Idle);
        var controller = new SwayBehaviorController(
            planner.Object,
            new DefaultMaydayDirectMotionCommander(structure, planner.Object),
            CancellationToken.None,
            TimeProvider.System,
            new RecordingFatalErrorHandler());
        await controller.StopAsync(CancellationToken.None);

        // When
        controller.Start();

        // Then
        AssertTipsOnFootprints(structure);
        planner.VerifySet(p => p.Goal = It.Is<Option<Timed<Motion>>>(g => g.IsSome), Times.Never);
    }

    [Fact]
    public async Task GivenSwaySettingGoals_WhenStopAsync_ThenClearsTheGoalCompletesOnceThePlannerIsIdleAndStartReturns()
    {
        // Given
        using CancellationTokenSource cts = new();
        var structure = MaydayTestObjectMother.CreateEchoStructureWithDefaultMap();
        var planner = MaydayTestObjectMother.CreatePlannerWithDefaultMap(structure, TimeProvider.System);
        var controller = new SwayBehaviorController(
            planner,
            new DefaultMaydayDirectMotionCommander(structure, planner),
            cts.Token,
            TimeProvider.System,
            new RecordingFatalErrorHandler());
        var startTask = Task.Run(controller.Start);
        await WaitUntil(() => planner.Goal.IsSome);

        // When
        var stopTask = controller.StopAsync(CancellationToken.None);
        var goalClearedAtOnce = planner.Goal.IsNone;
        await stopTask.WaitAsync(MaxWait);

        // Then
        Assert.True(goalClearedAtOnce);
        Assert.True(planner.Status.IsIdle);
        // The sway loop sees its cancelled token at the end of its 0.25 s renewal.
        await startTask.WaitAsync(MaxWait);
        Assert.True(planner.Goal.IsNone);
        Assert.False(cts.IsCancellationRequested);

        // Ends the planner's loop.
        await cts.CancelAsync();
    }

    [Fact]
    public async Task GivenSwayAfterWakeUp_WhenItSetsGoals_ThenRenewsThemWithinTheGoalTimeoutWithATwistAndWidthNearTheDefault()
    {
        // Given
        // The planner zeroes a twist that is not renewed within its goal timeout of 0.5 s.
        using CancellationTokenSource cts = new();
        var stopwatch = System.Diagnostics.Stopwatch.StartNew();
        List<(TimeSpan SetAt, Option<Timed<Motion>> Goal)> sets = [];
        var planner = new Mock<MaydayMotionPlanner>();
        planner.Setup(p => p.Status).Returns(MaydayPlannerStatus.Idle);
        // Sway's widths stay around the default even when the goal it takes over has another width.
        planner.Setup(p => p.Goal).Returns(
            Option<Timed<Motion>>.Some(
                Timed<Motion>.Passed(Motion.StandingStill with { StanceRadius = Stance.DefaultStanceRadius * 0.9 })));
        planner.SetupSet(p => p.Goal = It.IsAny<Option<Timed<Motion>>>())
            .Callback<Option<Timed<Motion>>>(g =>
            {
                lock (sets)
                    sets.Add((stopwatch.Elapsed, g));
            });
        var controller = new SwayBehaviorController(
            planner.Object,
            Mock.Of<MaydayDirectMotionCommander>(),
            cts.Token,
            TimeProvider.System,
            new RecordingFatalErrorHandler());
        var startTask = Task.Run(controller.Start);

        // When
        await WaitUntil(() =>
        {
            lock (sets)
                return sets.Count >= 10;
        });
        await cts.CancelAsync();
        await startTask.WaitAsync(MaxWait);

        // Then
        var goals = sets.Select(s => s.Goal.IfNone(() => throw new InvalidOperationException("A goal was cleared.")))
            .ToList();
        var longestGap = sets.Zip(sets.Skip(1)).Max(p => p.Second.SetAt - p.First.SetAt);
        Assert.True(
            longestGap < TimeSpan.FromSeconds(0.4),
            $"{longestGap.TotalSeconds:F3} s passed between two goals, near the 0.5 s goal timeout.");
        Assert.Contains(goals, g => g.Target.Twist != Twist.Zero);
        Assert.All(goals, g => Assert.True(
            (g.Target.StanceRadius - Stance.DefaultStanceRadius).Abs()
                <= Stance.DefaultStanceRadius * SwayStep.MaxStanceWidthShare,
            $"Stance width {g.Target.StanceRadius.Centimeters:F2} cm is far from the default."));
        Assert.True(goals.Select(g => g.ArrivalTime).Distinct().Count() < goals.Count, "No goal was renewed.");
    }

    [Fact]
    public async Task GivenPlannerStillMovingItsFeet_WhenStopAsync_ThenCompletesOnlyOnceThePlannerIsIdle()
    {
        // Given
        var idle = false;
        var planner = new Mock<MaydayMotionPlanner>();
        planner.Setup(p => p.Status)
            .Returns(() => MaydayPlannerStatus.Idle with { IsIdle = Volatile.Read(ref idle) });
        var controller = new SwayBehaviorController(
            planner.Object,
            Mock.Of<MaydayDirectMotionCommander>(),
            CancellationToken.None,
            TimeProvider.System,
            new RecordingFatalErrorHandler());

        // When
        var stopTask = controller.StopAsync(CancellationToken.None);
        await Task.Delay(TimeSpan.FromMilliseconds(200));
        var completedBeforeIdle = stopTask.IsCompleted;
        Volatile.Write(ref idle, true);

        // Then
        await stopTask.WaitAsync(MaxWait);
        Assert.False(completedBeforeIdle);
        planner.VerifySet(p => p.Goal = Option<Timed<Motion>>.None);
    }

    [Fact]
    public async Task GivenPlannerThatNeverTurnsIdle_WhenStopAsyncWithADeadline_ThenCompletesAtTheDeadlineWithoutFailing()
    {
        // Given
        var planner = new Mock<MaydayMotionPlanner>();
        planner.Setup(p => p.Status).Returns(MaydayPlannerStatus.Idle with { IsIdle = false });
        var controller = new SwayBehaviorController(
            planner.Object,
            Mock.Of<MaydayDirectMotionCommander>(),
            CancellationToken.None,
            TimeProvider.System,
            new RecordingFatalErrorHandler());
        using CancellationTokenSource deadline = new(TimeSpan.FromMilliseconds(200));

        // When
        var stopTask = controller.StopAsync(deadline.Token);

        // Then
        await stopTask.WaitAsync(MaxWait);
        Assert.True(stopTask.IsCompletedSuccessfully);
        Assert.True(deadline.IsCancellationRequested);
    }

    // Within the posture map's accuracy of about 1 cm, plus rounding across cells.
    static readonly Length FootprintTolerance = Length.FromCentimeters(1.2);

    static void AssertTipsOnFootprints(MaydayStructureView structure)
    {
        var tips = structure.GetPositionsOf(LinkName.Tip);
        var footprints = Stance.GetTipPositionsInThoraxFrameFor(Motion.StandingStill);
        foreach (var legId in MaydayLegId.AllLegIds)
            TestObjectFactory.AssertXyzEqual(legId.ToString(), footprints[legId], tips[legId], FootprintTolerance);
    }

    // Only guards against a hung test; wake-up takes 3 s and a sway renewal 0.25 s.
    static readonly TimeSpan MaxWait = TimeSpan.FromSeconds(10);

    static async Task WaitUntil(Func<bool> condition)
    {
        var deadline = DateTime.UtcNow + MaxWait;
        while (!condition())
        {
            Assert.True(DateTime.UtcNow < deadline, "The condition did not become true in time.");
            await Task.Delay(TimeSpan.FromMilliseconds(10));
        }
    }
}
