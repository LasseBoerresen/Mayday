using JetBrains.Annotations;
using LanguageExt;
using Mayday.Behaviors;
using Mayday.Behaviors.Internal;
using Mayday.Domain;
using Mayday.Domain.MotionPlanning;
using MaydayTests.Integration.Domain.MotionPlanning.Base;
using Moq;
using RobotDomain.Geometry;
using RobotDomain.Motion;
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
    public void GivenCancelledToken_WhenStart_ThenSitsAndReturnsWithoutStandingUpOrSettingAGoal()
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
        Assert.All(structure.GetPostures(), posture => Assert.Equal(MaydayLegPosture.Sitting, posture));
        Assert.True(planner.Goal.IsNone);
    }

    [Fact]
    public void GivenCancelledToken_WhenStart_ThenStartsThePlannerBeforeWakingUp()
    {
        // Given
        // The planner works out the legs' regions, which takes seconds, while the robot stands up.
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
        Assert.Equal(["planner starts", "legs move"], calls);
    }

    [Fact]
    public async Task GivenStopBeforeStart_WhenStart_ThenSitsAndReturnsWithoutStandingUpOrSettingAGoal()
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
        Assert.All(structure.GetPostures(), posture => Assert.Equal(MaydayLegPosture.Sitting, posture));
        planner.VerifySet(p => p.Goal = It.Is<Option<Timed<Motion>>>(g => g.IsSome), Times.Never);
    }

    [Fact]
    public async Task GivenSwaySettingGoalsAfterStandingUp_WhenStopAsync_ThenClearsTheGoalCompletesOnceThePlannerIsIdleAndStartReturns()
    {
        // Given
        using CancellationTokenSource cts = new();
        var structure = MaydayTestObjectMother.CreateEchoStructureWithDefaultMap();
        SimulatedClock clock = new();
        var planner = new PlannerTickedByTheClock(
            MaydayTestObjectMother.CreatePlannerWithDefaultMap(structure, clock), clock);
        var controller = new SwayBehaviorController(
            planner,
            new DefaultMaydayDirectMotionCommander(structure, planner),
            cts.Token,
            clock,
            new RecordingFatalErrorHandler());
        var startTask = Task.Run(controller.Start);
        // The stand-up sets its standing goals; sway's own goals lean elsewhere. Once sway has set one, the clock stands
        // still until the test runs it, as the scheduler sway runs on waits without a timer.
        await WaitUntil(() => planner.Goal.Exists(g => !IsStandUpGoal(g.Target)), StandUpMaxWait);
        var tipsWhenSwayStarted = structure.GetPositionsOf(LinkName.Tip);

        // When
        var stopTask = controller.StopAsync(CancellationToken.None);
        var goalClearedAtOnce = planner.Goal.IsNone;
        await stopTask.WaitAsync(MaxWait);

        // Then
        AssertTipsOnFootprints(tipsWhenSwayStarted);
        Assert.True(goalClearedAtOnce);
        Assert.True(planner.Status.IsIdle);
        // The sway loop sees its cancelled token at the end of its 0.25 s renewal.
        clock.RunFor(SwayGoals.RenewalInterval);
        await startTask.WaitAsync(MaxWait);
        Assert.True(planner.Goal.IsNone);
        Assert.False(cts.IsCancellationRequested);
    }

    [Fact]
    public void GivenStopRequestedAsTheStandUpEnds_WhenStart_ThenReturnsWithoutASwayGoal()
    {
        // Given
        // The mocked planner already holds the standing lean with every foot home, so the stand-up ends as soon as it
        // sets its standing goals; the first requests the stop, after the stand-up's last check of its token.
        var planner = new Mock<MaydayMotionPlanner>();
        planner.Setup(p => p.Status).Returns(StandingAtTheFootprints);
        SwayBehaviorController? controller = null;
        planner.SetupSet(p => p.Goal = It.Is<Option<Timed<Motion>>>(g => g.IsSome))
            .Callback(() => controller!.StopAsync(CancellationToken.None));
        controller = new SwayBehaviorController(
            planner.Object,
            Mock.Of<MaydayDirectMotionCommander>(),
            CancellationToken.None,
            new SimulatedClock(),
            new RecordingFatalErrorHandler());

        // When
        controller.Start();

        // Then
        planner.VerifySet(
            p => p.Goal = It.Is<Option<Timed<Motion>>>(g => g.Exists(t => !IsStandUpGoal(t.Target))),
            Times.Never);
    }

    [Fact]
    public async Task GivenSwayStandingUp_WhenStopAsync_ThenTheStandUpEndsWithoutAGoalAndStartReturns()
    {
        // Given
        using CancellationTokenSource cts = new();
        var structure = MaydayTestObjectMother.CreateEchoStructureWithDefaultMap();
        SimulatedClock clock = new();
        var planner = new PlannerTickedByTheClock(
            MaydayTestObjectMother.CreatePlannerWithDefaultMap(structure, clock), clock);
        var controller = new SwayBehaviorController(
            planner,
            new DefaultMaydayDirectMotionCommander(structure, planner),
            cts.Token,
            clock,
            new RecordingFatalErrorHandler());
        // The stand-up sets the standing goal once its feet hover over their footprints.
        Task? stopTask = null;
        var stopRequested = false;
        clock.Ticked += () =>
        {
            // The stop itself waits on the clock, which ticks again meanwhile.
            if (stopRequested || planner.Goal.IsNone)
                return;
            stopRequested = true;
            stopTask = controller.StopAsync(CancellationToken.None);
        };

        // When
        await Task.Run(controller.Start).WaitAsync(StandUpMaxWait);

        // Then
        Assert.NotNull(stopTask);
        await stopTask.WaitAsync(MaxWait);
        Assert.True(planner.Goal.IsNone);
        Assert.True(planner.Status.IsIdle);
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
        // Already at the standing lean with every foot home, so the stand-up ends once its feet hover over their
        // footprints.
        planner.Setup(p => p.Status).Returns(StandingAtTheFootprints);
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
        await WaitUntil(
            () =>
            {
                lock (sets)
                    return sets.Count >= 10;
            },
            StandUpMaxWait);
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
        // The stand-up's goal at the rise width is not sway's.
        Assert.All(goals.Where(g => !IsStandUpGoal(g.Target)), g => Assert.True(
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

    // The planner, ticked by the simulated clock from when it is started, instead of by its own loop.
    sealed class PlannerTickedByTheClock(TrackingMaydayMotionPlanner planner, SimulatedClock clock) : MaydayMotionPlanner
    {
        public void Start(CancellationToken ct) => clock.Ticked += planner.TickOnce;

        public Option<Timed<Motion>> Goal
        {
            get => planner.Goal;
            set => planner.Goal = value;
        }

        public Option<MotionPlan<Motion>> Plan => planner.Plan;

        public MaydayPlannerStatus Status => planner.Status;
    }

    // A planner holding the body at the standing lean on feet grounded at their default footprints.
    static readonly MaydayPlannerStatus StandingAtTheFootprints = MaydayPlannerStatus.Idle with
    {
        AppliedLean = Option<Transform>.Some(Motion.StandingStill.Lean),
        Legs = MaydayStructureSet<MaydayPlannerStatus.LegStatus>.FromLegDict(MaydayLegId.AllLegIds.ToDictionary(
            l => l,
            l => new MaydayPlannerStatus.LegStatus(
                MaydayPlannerStatus.Phase.Grounded,
                Stance.GetFootprintInGroundFrameFor(l, Stance.DefaultStanceRadius),
                Length.Zero,
                0,
                MaydayPlannerStatus.Block.None,
                false))),
    };

    // The goals the stand-up sets: standing at the width the body rises at, then at the default width.
    static bool IsStandUpGoal(Motion target) =>
        target == Motion.StandingStill
        || target == Motion.StandingStill with { StanceRadius = StandUpSitDown.RiseStanceRadius };

    // Within the posture map's accuracy of about 1 cm, plus rounding across cells.
    static readonly Length FootprintTolerance = Length.FromCentimeters(1.2);

    static void AssertTipsOnFootprints(MaydayStructureSet<Xyz> tips)
    {
        var footprints = Stance.GetTipPositionsInThoraxFrameFor(Motion.StandingStill);
        foreach (var legId in MaydayLegId.AllLegIds)
            TestObjectFactory.AssertXyzEqual(legId.ToString(), footprints[legId], tips[legId], FootprintTolerance);
    }

    // Only guard against a hung test. A sway renewal takes 0.25 s; standing up takes about 8 s once the planner has
    // worked out the legs' regions, which takes about 12 s.
    static readonly TimeSpan MaxWait = TimeSpan.FromSeconds(10);
    static readonly TimeSpan StandUpMaxWait = TimeSpan.FromMinutes(1);

    static async Task WaitUntil(Func<bool> condition, TimeSpan? timeout = null)
    {
        var deadline = DateTime.UtcNow + (timeout ?? MaxWait);
        while (!condition())
        {
            Assert.True(DateTime.UtcNow < deadline, "The condition did not become true in time.");
            await Task.Delay(TimeSpan.FromMilliseconds(10));
        }
    }
}
