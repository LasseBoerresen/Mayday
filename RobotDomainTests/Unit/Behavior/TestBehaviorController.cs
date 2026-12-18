using Generic.Terminals;
using RobotDomain.Behavior;

namespace RobotDomainTests.Unit.Behavior;

/// <summary>The one command <see cref="TestBehaviorController"/> knows.</summary>
public enum TestCommand
{
    Do,
}

/// <summary>
/// A concrete <see cref="TerminalBehaviorController{TCommand}"/> that counts the commands it executes and the times it
/// sleeps. Reset <see cref="CommandMayFinish"/> to hold a command in progress until the test sets it.
/// </summary>
sealed class TestBehaviorController(Terminal terminal, CancellationToken cancelToken)
    : TerminalBehaviorController<TestCommand>(terminal, cancelToken)
{
    int _executedCommands;
    int _sleeps;

    public int ExecutedCommands => Volatile.Read(ref _executedCommands);

    public int Sleeps => Volatile.Read(ref _sleeps);

    /// <summary>Set when a command starts executing.</summary>
    public ManualResetEventSlim CommandStarted { get; } = new();

    /// <summary>A command in progress waits for this before it finishes. Set at first.</summary>
    public ManualResetEventSlim CommandMayFinish { get; } = new(initialState: true);

    protected override void WakeUpBehavior()
    {
    }

    protected override void SleepBehavior() => Interlocked.Increment(ref _sleeps);

    protected override void ExecuteCommand(TestCommand command)
    {
        Interlocked.Increment(ref _executedCommands);
        CommandStarted.Set();
        CommandMayFinish.Wait();
    }

    protected override void PrintUpdate()
    {
    }
}
