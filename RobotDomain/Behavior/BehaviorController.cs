using LanguageExt;

namespace RobotDomain.Behavior;

/// <summary>
/// Decides what a robot does: started once by its robot, which also asks it to stop.
/// </summary>
public interface BehaviorController
{
    /// <summary>
    /// Starts the behavior. Implementations may block the calling thread until the behavior ends.
    /// </summary>
    Unit Start();

    /// <summary>
    /// Asks the behavior to stop gracefully: to finish what it is doing and leave the robot holding still, while
    /// the robot's planner and joint loops still run.
    /// </summary>
    /// <param name="deadline">
    /// Cancelled when the caller stops waiting. The behavior may still be stopping then; the caller goes on to cancel
    /// the robot's loops.
    /// </param>
    /// <returns>
    /// A task that completes when the behavior has stopped or when <paramref name="deadline"/> is cancelled,
    /// whichever comes first. It never fails because of the deadline. Called before <see cref="Start"/>, or before
    /// the behavior has started its loop, it may complete at once; the behavior then ends soon after it starts,
    /// without running its loop.
    /// </returns>
    Task StopAsync(CancellationToken deadline);
}
