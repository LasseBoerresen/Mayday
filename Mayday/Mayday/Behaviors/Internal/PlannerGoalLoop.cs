using LanguageExt;
using Mayday.Domain.MotionPlanning;
using RobotDomain.Time;
using Duration = UnitsNet.Duration;

namespace Mayday.Behaviors.Internal;

/// <summary>
/// The loop of a behavior that moves the robot only by the planner's goal: it starts the planner, asks the behavior for
/// its next goal every interval, and stops gracefully, after which no goal is set. The behavior decides the goal; only
/// this loop sets it on the planner.
/// </summary>
/// <param name="motionPlanner">The planner whose goal the loop sets.</param>
/// <param name="ct">The robot's token: the planner runs until it is cancelled, and the loop ends with it.</param>
/// <param name="timeProvider">The clock that paces the loop.</param>
/// <param name="fatalErrorHandler">Receives an error that ends the loop.</param>
public sealed class PlannerGoalLoop(
    MaydayMotionPlanner motionPlanner,
    CancellationToken ct,
    TimeProvider timeProvider,
    FatalErrorHandler fatalErrorHandler)
{
    // Ends the loop on a graceful stop, while the planner keeps the robot's shared token until the hard cancel.
    readonly CancellationTokenSource _loopCancelTokenSource = CancellationTokenSource.CreateLinkedTokenSource(ct);

    // Guards _stopRequested and the goal the loop sets, so no goal is set after a stop has cleared it.
    readonly Lock _stopLock = new();
    bool _stopRequested;

    // The planner's tick: its status cannot change faster.
    static readonly TimeSpan IdlePollInterval = TimeSpan.FromMilliseconds(50);

    /// <summary>
    /// Starts the planner, then blocks while it sets the planner's goal to what <paramref name="nextGoal"/> returns, none
    /// included, every <paramref name="interval"/>, until <see cref="End"/>, a stop or the robot's token ends the loop. After
    /// a stop requested before it, it returns without calling it.
    /// </summary>
    public void Run(Func<Option<Timed<Motion>>> nextGoal, TimeSpan interval)
    {
        motionPlanner.Start(ct);
        PeriodicScheduler periodicScheduler = new(timeProvider, fatalErrorHandler);
        periodicScheduler.Run(
            () => SetUnlessStopped(nextGoal), Duration.FromSeconds(interval.TotalSeconds), _loopCancelTokenSource.Token);
    }

    /// <summary>
    /// Ends the loop after the current call, whose goal is still set and stays: for a behavior that is done.
    /// </summary>
    public void End() => _loopCancelTokenSource.Cancel();

    /// <summary>
    /// Clears the planner's goal, ends the loop, and completes once the planner is idle, with every foot down and the
    /// body at rest, or when <paramref name="deadline"/> is cancelled, whichever comes first; it never fails because of
    /// the deadline. It does not wait for <see cref="Run"/>, which returns up to one interval later.
    /// </summary>
    public async Task StopAsync(CancellationToken deadline)
    {
        lock (_stopLock)
        {
            _stopRequested = true;
            motionPlanner.Goal = Option<Timed<Motion>>.None;
        }

        await _loopCancelTokenSource.CancelAsync();

        try
        {
            while (!motionPlanner.Status.IsIdle)
                await Task.Delay(IdlePollInterval, timeProvider, deadline);
        }
        catch (OperationCanceledException) when (deadline.IsCancellationRequested)
        {
            // The deadline passed first; the caller stops the robot's loops anyway.
        }
    }

    void SetUnlessStopped(Func<Option<Timed<Motion>>> nextGoal)
    {
        lock (_stopLock)
        {
            if (!_stopRequested)
                motionPlanner.Goal = nextGoal();
        }
    }
}
