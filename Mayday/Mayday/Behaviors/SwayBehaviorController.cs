using LanguageExt;
using Mayday.Behaviors.Internal;
using Mayday.Domain;
using Mayday.Domain.MotionPlanning;
using RobotDomain.Behavior;
using RobotDomain.Time;
using UnitsNet;
using Duration = UnitsNet.Duration;

namespace Mayday.Behaviors;

public class SwayBehaviorController(
    MaydayMotionPlanner motionPlanner,
    MaydayDirectMotionCommander directMotionCommander,
    CancellationToken ct,
    TimeProvider timeProvider,
    FatalErrorHandler fatalErrorHandler) 
    : BehaviorController
{
    readonly SwayGoals _goals = new(new Random(), ReachBudget.Measured);
    readonly StandUpSitDown _standUp = new(directMotionCommander, motionPlanner, timeProvider);

    // Ends the sway loop on a graceful stop, while the planner keeps the robot's shared token until the hard cancel.
    readonly CancellationTokenSource _loopCancelTokenSource = CancellationTokenSource.CreateLinkedTokenSource(ct);

    // Guards _stopRequested and the goal the loop sets, so no sway goal is set after a stop has cleared it. The
    // stand-up sets its standing goal outside it: one set just as a stop clears the goal is cleared again when the
    // stand-up sees its cancelled token, within one 50 ms poll.
    readonly Lock _stopLock = new();
    bool _stopRequested;
    
    /// <summary>
    /// Blocks while the behavior runs: starts the planner, stands up from sitting onto its footprints without dragging
    /// a loaded foot (<see cref="StandUpSitDown.StandUp"/>), then sways until stopped or <c>ct</c> is cancelled: every
    /// 5 s it picks a new lean, body pose near where it started and stance width, and every 0.25 s it sets the goal
    /// again with the twist that walks the body toward that pose, so the robot steps while it sways but stays where it
    /// started. A stop requested before or during the stand-up ends it where it is and returns without a goal set.
    /// </summary>
    public Unit Start()
    {
        // The planner first, so it works out the legs' regions while the legs move through the air; without a goal it
        // sends nothing.
        motionPlanner.Start(ct);

        if (!StoodUp())
            return Unit.Default;

        lock (_stopLock)
        {
            if (_stopRequested)
                return Unit.Default;
        }

        PeriodicScheduler periodicScheduler = new(timeProvider, fatalErrorHandler);
        periodicScheduler.Run(
            SwayOnce, Duration.FromSeconds(SwayGoals.RenewalInterval.TotalSeconds), _loopCancelTokenSource.Token);
        
        return Unit.Default;
    }

    /// <summary>
    /// Clears the planner's goal, so no further lean or twist is planned, ends the sway loop, and completes once the
    /// planner is idle, with every foot down and the body at rest, or when <paramref name="deadline"/> is cancelled,
    /// whichever comes first; it never fails because of the deadline. It does not wait for <see cref="Start"/>, which
    /// returns up to one 0.25 s renewal later. The planner keeps running until the robot cancels <c>ct</c>.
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

    // The planner's tick: its status cannot change faster.
    static readonly TimeSpan IdlePollInterval = TimeSpan.FromMilliseconds(50);

    /// <summary>
    /// Sets the goal again, renewing its twist toward the current target's body pose from the pose the planner reports;
    /// every 5 s, a new target with a random lean within the measured reach budget, a random body pose near where the
    /// sway started and a random stance width near the default, whose lean arrives at the end of those 5 s.
    /// </summary>
    void SwayOnce()
    {
        lock (_stopLock)
        {
            if (!_stopRequested)
                SetNextGoal();
        }
    }

    void SetNextGoal()
    {
        var next = _goals.Next(timeProvider.GetUtcNow(), motionPlanner.Status.Pose);
        motionPlanner.Goal = next.Goal;
        if (next.IsNewTarget)
            WriteTarget(next.Target);
    }

    // True once the robot stands; false when a stop or a cancellation ended the stand-up.
    bool StoodUp()
    {
        try
        {
            _standUp.StandUp(_loopCancelTokenSource.Token);
            return true;
        }
        catch (OperationCanceledException) when (_loopCancelTokenSource.IsCancellationRequested)
        {
            return false;
        }
    }

    static void WriteTarget(SwayTarget target) =>
        Console.WriteLine(
            $"Goal lean: {target.Lean.Xyz}, rotation {target.Lean.Q.Angle.Revolutions:F3} rev; "
            + $"body: {target.BodyPose.Xyz}, turn {SwayStep.TurnOf(target.BodyPose).Revolutions:F3} rev; "
            + $"stance width {target.StanceRadius.Centimeters:F2} cm");
}
