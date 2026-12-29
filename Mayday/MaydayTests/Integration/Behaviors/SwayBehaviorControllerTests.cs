using JetBrains.Annotations;
using LanguageExt;
using Mayday.Behaviors;
using Mayday.Behaviors.Internal;
using Mayday.Domain;
using Mayday.Domain.MotionPlanning;
using MaydayTests.Integration.Domain.MotionPlanning.Base;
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

[TestSubject(typeof(SwayBehaviorController))]
public class SwayBehaviorControllerTests
{
    [Fact]
    public void GivenCancelledToken_WhenStart_ThenStartsThePlannerAndReturnsWithoutSettingAGoal()
    {
        // Given
        using CancellationTokenSource cts = new();
        cts.Cancel();
        var planner = new Mock<MaydayMotionPlanner>();
        planner.Setup(p => p.Status).Returns(MaydayPlannerStatus.Idle);
        var controller = new SwayBehaviorController(
            planner.Object, cts.Token, TimeProvider.System, new RecordingFatalErrorHandler());

        // When
        controller.Start();

        // Then
        planner.Verify(p => p.Start(cts.Token), Times.Once);
        planner.VerifySet(p => p.Goal = It.IsAny<Option<Timed<Motion>>>(), Times.Never);
    }

    [Fact]
    public async Task GivenStopBeforeStart_WhenStart_ThenReturnsWithoutSettingAGoal()
    {
        // Given
        var planner = new Mock<MaydayMotionPlanner>();
        planner.Setup(p => p.Status).Returns(MaydayPlannerStatus.Idle);
        var controller = new SwayBehaviorController(
            planner.Object, CancellationToken.None, TimeProvider.System, new RecordingFatalErrorHandler());
        await controller.StopAsync(CancellationToken.None);

        // When
        controller.Start();

        // Then
        planner.VerifySet(p => p.Goal = It.Is<Option<Timed<Motion>>>(g => g.IsSome), Times.Never);
    }

    [Fact]
    public async Task GivenSwaySettingGoalsAfterStandingUp_WhenStopAsync_ThenClearsTheGoalCompletesOnceThePlannerIsIdleAndStartReturns()
    {
        // Given
        using CancellationTokenSource cts = new();
        var structure = CreateSittingStructure();
        SimulatedClock clock = new();
        var planner = new PlannerTickedByTheClock(
            MaydayTestObjectMother.CreatePlannerWithDefaultMap(structure, clock), clock);
        var controller = new SwayBehaviorController(
            planner,
            cts.Token,
            clock,
            new RecordingFatalErrorHandler());
        var startTask = Task.Run(controller.Start);
        // The clock stands still until the test runs it, as the scheduler sway runs on waits without a timer. Sway's own
        // goals lean elsewhere than its standing goal.
        var heightWhenSwayStarted = Length.Zero;
        await WaitUntil(
            () =>
            {
                if (planner.Goal.Exists(g => g.Target != Motion.StandingStill))
                    return true;
                clock.RunFor(SwayGoals.RenewalInterval);
                heightWhenSwayStarted = planner.Status.AppliedLean.Map(lean => lean.Xyz.Z).IfNone(Length.Zero);
                return false;
            },
            StandUpMaxWait);

        // When
        var stopTask = controller.StopAsync(CancellationToken.None);
        var goalClearedAtOnce = planner.Goal.IsNone;
        await stopTask.WaitAsync(MaxWait);

        // Then
        Assert.Equal(Motion.StandingStill.Lean.Xyz.Z.Meters, heightWhenSwayStarted.Meters, 0.003);
        Assert.True(goalClearedAtOnce);
        Assert.True(planner.Status.IsIdle);
        // The sway loop sees its cancelled token at the end of its 0.25 s renewal.
        clock.RunFor(SwayGoals.RenewalInterval);
        await startTask.WaitAsync(MaxWait);
        Assert.True(planner.Goal.IsNone);
        Assert.False(cts.IsCancellationRequested);
    }

    [Fact]
    public async Task GivenSwayStandingUp_WhenStopAsync_ThenTheStandUpEndsWithoutAGoalAndStartReturns()
    {
        // Given
        using CancellationTokenSource cts = new();
        var structure = CreateSittingStructure();
        SimulatedClock clock = new();
        var planner = new PlannerTickedByTheClock(
            MaydayTestObjectMother.CreatePlannerWithDefaultMap(structure, clock), clock);
        var controller = new SwayBehaviorController(planner, cts.Token, clock, new RecordingFatalErrorHandler());
        var startTask = Task.Run(controller.Start);
        await WaitUntil(() => planner.Goal.IsSome);
        clock.RunFor(TimeSpan.FromSeconds(1));
        var heightAtStop = planner.Status.AppliedLean.Map(lean => lean.Xyz.Z).IfNone(Length.Zero);

        // When
        await controller.StopAsync(CancellationToken.None).WaitAsync(MaxWait);

        // Then
        Assert.InRange(
            heightAtStop,
            Motion.Sitting.Lean.Xyz.Z - Length.FromMeters(0.001),
            Motion.StandingStill.Lean.Xyz.Z - Length.FromMeters(0.01));
        clock.RunFor(SwayGoals.RenewalInterval);
        await startTask.WaitAsync(MaxWait);
        Assert.True(planner.Goal.IsNone);
        Assert.True(planner.Status.IsIdle);
    }

    [Fact]
    public async Task GivenSwayAfterWakeUp_WhenItSetsGoals_ThenRenewsThemWithinTheGoalTimeoutWithATwistAndWidthNearTheDefault()
    {
        // Given
        // The planner zeroes a twist that is not renewed within its goal timeout of 0.5 s.
        using CancellationTokenSource cts = new();
        SimulatedClock clock = new();
        List<(DateTimeOffset SetAt, Option<Timed<Motion>> Goal)> sets = [];
        var planner = new Mock<MaydayMotionPlanner>();
        // Already at the standing lean, so sway starts at once.
        planner.Setup(p => p.Status).Returns(StandingAtTheFootprints);
        // Sway's widths stay around the default even when the goal it takes over has another width.
        planner.Setup(p => p.Goal).Returns(
            Option<Timed<Motion>>.Some(
                Timed<Motion>.Passed(Motion.StandingStill with { StanceRadius = Stance.DefaultStanceRadius * 0.9 })));
        planner.SetupSet(p => p.Goal = It.IsAny<Option<Timed<Motion>>>())
            .Callback<Option<Timed<Motion>>>(g =>
            {
                lock (sets)
                    sets.Add((clock.GetUtcNow(), g));
            });
        var controller = new SwayBehaviorController(
            planner.Object,
            cts.Token,
            clock,
            new RecordingFatalErrorHandler());
        var startTask = Task.Run(controller.Start);

        // When
        // The clock stands still until the test runs it, one renewal at a time.
        // A sway that renewed its goal later than that would never set the next one.
        int SetsSoFar()
        {
            lock (sets)
                return sets.Count;
        }

        bool SwayHasSetAGoal()
        {
            lock (sets)
                return sets.Count > 0;
        }

        await WaitUntil(SwayHasSetAGoal, StandUpMaxWait);
        for (var renewal = 0; renewal < 10; renewal++)
        {
            var before = SetsSoFar();
            clock.RunFor(SwayGoals.RenewalInterval);
            await WaitUntil(() => SetsSoFar() > before);
        }

        await cts.CancelAsync();
        clock.RunFor(SwayGoals.RenewalInterval);
        await startTask.WaitAsync(MaxWait);

        // Then
        var goals = sets.Select(s => s.Goal.IfNone(() => throw new InvalidOperationException("A goal was cleared.")))
            .ToList();
        var longestGap = sets.Zip(sets.Skip(1)).Max(p => p.Second.SetAt - p.First.SetAt);
        Assert.True(
            longestGap < TimeSpan.FromSeconds(0.4),
            $"{longestGap.TotalSeconds:F3} s passed between two goals, near the 0.5 s goal timeout.");
        Assert.Contains(goals, g => g.Target.Twist != Twist.Zero);
        Assert.DoesNotContain(goals, g => g.Target == Motion.StandingStill);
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

    static MaydayStructure CreateSittingStructure()
    {
        var structure = MaydayTestObjectMother.CreateEchoStructureWithDefaultMap();
        structure.SetPostureForAllLegs(Timed<MaydayLegPosture>.Passed(MaydayLegPosture.Sitting));
        return structure;
    }

    // Only guard against a hung test. A sway renewal takes 0.25 s; standing up takes about 5 s once the planner has
    // worked out the legs' regions, which takes about 2 s.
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
