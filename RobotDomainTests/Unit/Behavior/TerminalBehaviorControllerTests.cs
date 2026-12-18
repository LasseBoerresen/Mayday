using JetBrains.Annotations;
using Microsoft.Extensions.Time.Testing;
using RobotDomain.Behavior;
using TestSupport;
using Xunit;

namespace RobotDomainTests.Unit.Behavior;

[TestSubject(typeof(TerminalBehaviorController<>))]
public class TerminalBehaviorControllerTests
{
    // Only guards against a hung test; a correct controller is far faster.
    static readonly TimeSpan MaxWait = TimeSpan.FromSeconds(10);

    [Fact]
    public void GivenInputThatEnds_WhenStart_ThenExecutesItAndSleepsOnce()
    {
        // Given
        var controller = new TestBehaviorController(
            new TestTerminal(new Queue<string>([nameof(TestCommand.Do)])), CancellationToken.None);

        // When
        controller.Start();

        // Then
        Assert.Equal(1, controller.ExecutedCommands);
        Assert.Equal(1, controller.Sleeps);
    }

    [Fact]
    public void GivenCancelledToken_WhenStart_ThenReturnsWithoutSleeping()
    {
        // Given
        using CancellationTokenSource cts = new();
        cts.Cancel();
        var controller = new TestBehaviorController(
            new TestTerminal(new Queue<string>([nameof(TestCommand.Do)])), cts.Token);

        // When
        controller.Start();

        // Then
        Assert.Equal(0, controller.ExecutedCommands);
        Assert.Equal(0, controller.Sleeps);
    }

    [Fact]
    public void GivenNoStart_WhenStopAsync_ThenCompletesAtOnce()
    {
        // Given
        var controller = new TestBehaviorController(new BlockingTestTerminal(), CancellationToken.None);

        // When
        var stopTask = controller.StopAsync(CancellationToken.None);

        // Then
        Assert.True(stopTask.IsCompletedSuccessfully);
    }

    [Fact]
    public async Task GivenACommandInProgressAndAnotherQueued_WhenStopAsync_ThenTheLoopEndsAfterTheCurrentCommandAndSleeps()
    {
        // Given
        var terminal = new BlockingTestTerminal();
        terminal.InputLine(nameof(TestCommand.Do));
        terminal.InputLine(nameof(TestCommand.Do));
        var controller = new TestBehaviorController(terminal, CancellationToken.None);
        controller.CommandMayFinish.Reset();
        var startTask = Task.Run(controller.Start);
        Assert.True(controller.CommandStarted.Wait(MaxWait));

        // When
        var stopTask = controller.StopAsync(CancellationToken.None);
        Assert.False(stopTask.IsCompleted);
        controller.CommandMayFinish.Set();
        await stopTask.WaitAsync(MaxWait);

        // Then
        Assert.Equal(1, controller.ExecutedCommands);
        Assert.Equal(1, controller.Sleeps);
        await startTask.WaitAsync(MaxWait);
    }

    [Fact]
    public async Task GivenAStopDuringABlockedRead_WhenTheReadReturnsInvalidInput_ThenTheLoopSleepsWithoutReadingAgain()
    {
        // Given
        var terminal = new BlockingTestTerminal();
        var controller = new TestBehaviorController(terminal, CancellationToken.None);
        var startTask = Task.Run(controller.Start);
        Assert.True(terminal.Reading.Wait(MaxWait));
        var stopTask = controller.StopAsync(CancellationToken.None);

        // When
        terminal.InputLine("not a command");
        terminal.InputLine(nameof(TestCommand.Do));
        await stopTask.WaitAsync(MaxWait);

        // Then
        Assert.Equal(0, controller.ExecutedCommands);
        Assert.Equal(1, controller.Sleeps);
        await startTask.WaitAsync(MaxWait);
    }

    [Fact]
    public async Task GivenAStopDuringABlockedRead_WhenTheReadReturnsAValidCommand_ThenTheLoopSleepsWithoutExecutingIt()
    {
        // Given
        var terminal = new BlockingTestTerminal();
        var controller = new TestBehaviorController(terminal, CancellationToken.None);
        var startTask = Task.Run(controller.Start);
        Assert.True(terminal.Reading.Wait(MaxWait));
        var stopTask = controller.StopAsync(CancellationToken.None);

        // When
        terminal.InputLine(nameof(TestCommand.Do));
        await stopTask.WaitAsync(MaxWait);

        // Then
        Assert.Equal(0, controller.ExecutedCommands);
        Assert.Equal(1, controller.Sleeps);
        await startTask.WaitAsync(MaxWait);
    }

    [Fact]
    public async Task GivenABlockedRead_WhenStopAsyncWithADeadline_ThenCompletesAtTheDeadline()
    {
        // Given
        var terminal = new BlockingTestTerminal();
        var controller = new TestBehaviorController(terminal, CancellationToken.None);
        var startTask = Task.Run(controller.Start);
        Assert.True(terminal.Reading.Wait(MaxWait));
        FakeTimeProvider timeProvider = new();
        using CancellationTokenSource deadlineSource = new(TimeSpan.FromSeconds(2), timeProvider);

        // When
        var stopTask = controller.StopAsync(deadlineSource.Token);
        Assert.False(stopTask.IsCompleted);
        timeProvider.Advance(TimeSpan.FromSeconds(2));

        // Then
        await stopTask.WaitAsync(MaxWait);
        Assert.True(stopTask.IsCompletedSuccessfully);
        Assert.False(startTask.IsCompleted);

        // Releases the read, so the loop ends.
        terminal.EndInput();
        await startTask.WaitAsync(MaxWait);
    }
}
