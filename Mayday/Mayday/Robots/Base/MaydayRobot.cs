using LanguageExt;
using RobotDomain.Behavior;

namespace Mayday.Robots.Base;

/// <summary>
/// A composed Mayday: its behavior and the cancellation source that drives its planner and joint loops.
/// </summary>
public class MaydayRobot(BehaviorController behaviorController, CancellationTokenSource cancelTokenSource)
{
    /// <summary>Starts the behavior on the calling thread; blocks until it ends.</summary>
    public Unit Start() => behaviorController.Start();

    /// <summary>
    /// Stops gracefully, then hard: asks the behavior to stop and waits up to <paramref name="deadline"/> for it, then
    /// cancels the robot's loops, after which no command reaches the joints. Writes a warning to the console when
    /// the behavior had not stopped by the deadline.
    /// </summary>
    public async Task StopAsync(TimeSpan deadline)
    {
        using CancellationTokenSource deadlineSource = new(deadline);
        await behaviorController.StopAsync(deadlineSource.Token);

        if (deadlineSource.IsCancellationRequested)
            Console.WriteLine($"Warning: the behavior did not stop within {deadline}; cancelling the robot's loops.");

        await cancelTokenSource.CancelAsync();
    }

    /// <summary>
    /// Cancels the robot's loops at once, without waiting for the behavior: no further command reaches the joints.
    /// </summary>
    public void StopNow() => cancelTokenSource.Cancel();
}
