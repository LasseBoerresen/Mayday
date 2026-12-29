using JetBrains.Annotations;
using Mayday.Behaviors;
using Mayday.Domain;
using Mayday.Domain.MotionPlanning;
using MaydayTests.Integration.Domain.MotionPlanning.Base;
using Moq;
using RobotDomain.Geometry;
using RobotDomain.Time;
using Xunit;
using MaydayTestObjectMother = MaydayTests.Integration.Domain.Base.TestObjectMother;

namespace MaydayTests.Integration.Behaviors;

[TestSubject(typeof(BabyLegsBehaviorController))]
public class BabyLegsBehaviorControllerTests
{
    [Fact]
    public void GivenEchoStructure_WhenStartUntilTheFirstKick_ThenLegsAreNeutralAndEveryTipIsKickedAtMostTwoCentimetres()
    {
        // Given
        using CancellationTokenSource cts = new();
        var structure = MaydayTestObjectMother.CreateEchoStructureWithDefaultMap();
        var commander = new KickRecordingCommander(structure, cts);
        var controller = new BabyLegsBehaviorController(commander, cts, new SimulatedClock());

        // When
        controller.Start();

        // Then
        Assert.All(structure.GetPostures(), posture => Assert.Equal(MaydayLegPosture.Neutral, posture));
        var kick = Assert.Single(commander.Kicks);
        Assert.All(kick, delta =>
        {
            Assert.InRange(Math.Abs(delta.X.Meters), 0, 0.02);
            Assert.InRange(Math.Abs(delta.Y.Meters), 0, 0.02);
            Assert.InRange(Math.Abs(delta.Z.Meters), 0, 0.02);
        });
    }

    [Fact]
    public async Task GivenKickingBabyLegs_WhenStopAsync_ThenCompletesOnceStartHasReturnedWithoutCancellingTheRobot()
    {
        // Given
        using CancellationTokenSource cts = new();
        var structure = MaydayTestObjectMother.CreateEchoStructureWithDefaultMap();
        var commander = new KickCountingCommander(structure);
        var controller = new BabyLegsBehaviorController(commander, cts, new SimulatedClock());
        var startTask = Task.Run(controller.Start);
        Assert.True(commander.Kicked.Wait(MaxWait));

        // When
        await controller.StopAsync(CancellationToken.None).WaitAsync(MaxWait);

        // Then
        await startTask.WaitAsync(MaxWait);
        var kicksAtStop = commander.Kicks;
        await Task.Delay(TimeSpan.FromMilliseconds(50));
        Assert.Equal(kicksAtStop, commander.Kicks);
        Assert.False(cts.IsCancellationRequested);
    }

    [Fact]
    public async Task GivenStopBeforeStart_WhenStart_ThenSetsNeutralAndReturnsWithoutKicking()
    {
        // Given
        using CancellationTokenSource cts = new();
        var structure = MaydayTestObjectMother.CreateEchoStructureWithDefaultMap();
        var commander = new KickCountingCommander(structure);
        SimulatedClock clock = new();
        var started = clock.GetUtcNow();
        var controller = new BabyLegsBehaviorController(commander, cts, clock);
        var stopTask = controller.StopAsync(CancellationToken.None);
        Assert.True(stopTask.IsCompletedSuccessfully);

        // When
        await Task.Run(controller.Start).WaitAsync(MaxWait);

        // Then
        Assert.All(structure.GetPostures(), posture => Assert.Equal(MaydayLegPosture.Neutral, posture));
        Assert.Equal(0, commander.Kicks);
        // It waited for the neutral posture on the clock it was given, not on the real one.
        Assert.Equal(TimeSpan.FromSeconds(1), clock.GetUtcNow() - started);
    }

    [Fact]
    public async Task GivenTheNeutralPostureInProgress_WhenStopAsyncWithAPassedDeadline_ThenCompletesBeforeStartReturns()
    {
        // Given
        using CancellationTokenSource cts = new();
        using ManualResetEventSlim postureSet = new();
        var commander = new Mock<MaydayDirectMotionCommander>();
        commander
            .Setup(c => c.SetPosture(It.IsAny<Timed<MaydayLegPosture>>()))
            .Callback(() => postureSet.Set());
        var controller = new BabyLegsBehaviorController(commander.Object, cts, TimeProvider.System);
        var startTask = Task.Run(controller.Start);
        Assert.True(postureSet.Wait(MaxWait));

        // When
        var stopTask = controller.StopAsync(new CancellationToken(canceled: true));
        await stopTask.WaitAsync(MaxWait);

        // Then
        Assert.True(stopTask.IsCompletedSuccessfully);
        // Start is still in the neutral posture's 1 s wait, on the real clock, and returns after it without kicking.
        Assert.False(startTask.IsCompleted);
        await startTask.WaitAsync(MaxWait);
        commander.Verify(c => c.MoveTipPositions(It.IsAny<Timed<MaydayStructureSet<Xyz>>>()), Times.Never);
    }

    // Only guards against a hung test; the neutral posture takes 1 s.
    static readonly TimeSpan MaxWait = TimeSpan.FromSeconds(10);

    // Never started, so always idle.
    static MaydayMotionPlanner IdlePlanner(MaydayStructure structure) =>
        MaydayTestObjectMother.CreatePlannerWithDefaultMap(structure, TimeProvider.System);

    // Counts kicks without moving the tips, and signals the first.
    sealed class KickCountingCommander(MaydayStructure structure)
        : DefaultMaydayDirectMotionCommander(structure, IdlePlanner(structure))
    {
        int _kicks;

        public int Kicks => Volatile.Read(ref _kicks);

        public ManualResetEventSlim Kicked { get; } = new();

        public override void MoveTipPositions(Timed<MaydayStructureSet<Xyz>> tipDeltasTimed)
        {
            Interlocked.Increment(ref _kicks);
            Kicked.Set();
        }
    }

    // Records each kick and stops the behavior after the first.
    sealed class KickRecordingCommander(MaydayStructure structure, CancellationTokenSource cts)
        : DefaultMaydayDirectMotionCommander(structure, IdlePlanner(structure))
    {
        public List<MaydayStructureSet<Xyz>> Kicks { get; } = [];

        public override void MoveTipPositions(Timed<MaydayStructureSet<Xyz>> tipDeltasTimed)
        {
            Kicks.Add(tipDeltasTimed.Target);
            cts.Cancel();
        }
    }
}
