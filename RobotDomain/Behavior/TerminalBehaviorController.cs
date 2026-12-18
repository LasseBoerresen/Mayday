using Generic.Terminals;
using LanguageExt;

namespace RobotDomain.Behavior;

/// <summary>
/// A behavior driven by commands typed on a <see cref="Terminal"/>: it wakes up, then reads and executes commands
/// until input ends, a stop is requested or <c>cancelToken</c> is cancelled.
/// </summary>
public abstract class TerminalBehaviorController<TCommand>(Terminal terminal, CancellationToken cancelToken)
    : BehaviorController where TCommand : struct, Enum
{
    readonly TaskCompletionSource _loopEnded = new(TaskCreationOptions.RunContinuationsAsynchronously);
    volatile bool _started;
    volatile bool _stopRequested;

    /// <summary>
    /// Blocks while the behavior runs: wakes up, prints the command list, then reads and executes commands, printing
    /// an update after each. When input ends or a stop is requested it sleeps and returns. When <c>cancelToken</c>
    /// is cancelled, or a hook throws, it ends without sleeping.
    /// </summary>
    public Unit Start()
    {
        _started = true;
        try
        {
            RunUntilStopped();
        }
        finally
        {
            _loopEnded.TrySetResult();
        }

        return Unit.Default;
    }

    void RunUntilStopped()
    {
        WakeUp();

        PrintCommandList();
        while (!cancelToken.IsCancellationRequested)
        {
            var command = GetCommand();
            if (command == null) // terminal has no more inputs, or a stop was requested.
            {
                Sleep();
                break;
            }
            
            ExecuteCommand(command.Value);
        
            PrintUpdate();
        }
    }

    /// <summary>
    /// Requests a stop, which the loop sees before it reads its next command and when a read returns, so a line read
    /// after the request is not executed. Completes when <see cref="Start"/> has returned or at the deadline. A command
    /// being executed or a blocked terminal read finishes first. Before <see cref="Start"/>, completes at once.
    /// </summary>
    public async Task StopAsync(CancellationToken deadline)
    {
        _stopRequested = true;
        if (!_started)
            return;

        try
        {
            await _loopEnded.Task.WaitAsync(deadline);
        }
        catch (OperationCanceledException) when (deadline.IsCancellationRequested)
        {
            // The deadline passed first; the contract completes without failing.
        }
    }

    protected void WakeUp()
    {
        terminal.WriteLine("\nWaking up...");
        
        WakeUpBehavior();
    }

    protected abstract void WakeUpBehavior();

    protected void Sleep()
    {
        terminal.WriteLine("Going to sleep...");
        
        SleepBehavior();
    }

    protected abstract void SleepBehavior();


    protected abstract void ExecuteCommand(TCommand command);

    /// <returns>The next valid command, or null when input has ended or a stop was requested.</returns>
    TCommand? GetCommand()
    {
        // Also checked on each retry after invalid input.
        if (_stopRequested)
            return null;

        terminal.Write("Next command: ");
        var inputLine = terminal.ReadLine();
        if (inputLine == null || _stopRequested) 
            return null;

        var commandStringWasValid = Enum.TryParse<TCommand>(inputLine, ignoreCase: true, out var command);
        if (!commandStringWasValid)
        {
            terminal.WriteLine($"Invalid command: '{inputLine}'");
            return GetCommand();
        }

        return command;
    }

    protected abstract void PrintUpdate();
    
    void PrintCommandList()
    {
        var commandListString = Enum
            .GetValues<TCommand>()
            .Aggregate("\n", (s, pc) => s + $"{Convert.ToInt32(pc)}: {pc}\n");
     
        terminal.Write(commandListString);
    }
}