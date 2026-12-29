using LanguageExt;
using Mayday.Behaviors.Internal;
using Mayday.Domain;
using Mayday.Domain.MotionPlanning;
using RobotDomain.Behavior;
using RobotDomain.Time;
using UnitsNet;
using Duration = UnitsNet.Duration;
using Length = UnitsNet.Length;

namespace Mayday.Behaviors;

public class SwayBehaviorController(
    MaydayMotionPlanner motionPlanner,
    CancellationToken ct,
    TimeProvider timeProvider,
    FatalErrorHandler fatalErrorHandler) 
    : BehaviorController
{
    readonly SwayGoals _goals = new(new Random(), ReachBudget.Measured);

    // Ends the sway loop on a graceful stop, while the planner keeps the robot's shared token until the hard cancel.
    readonly CancellationTokenSource _loopCancelTokenSource = CancellationTokenSource.CreateLinkedTokenSource(ct);

    // Guards _stopRequested and the goal the loop sets, so no goal is set after a stop has cleared it.
    readonly Lock _stopLock = new();
    bool _stopRequested;

    bool _hasStoodUp;

    // Within this of the standing height, the body has stood up.
    static readonly Length StandingTolerance = Length.FromMeters(0.001);
    
    /// <summary>
    /// Blocks while the behavior runs: starts the planner, stands up by the goal <see cref="Motion.StandingStill"/>,
    /// from sitting, from legs in the air or already standing, then sways until stopped or <c>ct</c> is cancelled: every
    /// 5 s it picks a new lean, body pose near where it started and stance width, and every 0.25 s it sets the goal
    /// again with the twist that walks the body toward that pose, so the robot steps while it sways but stays where it
    /// started. It moves the robot only through the planner's goal. A stop requested before or during the stand-up ends it
    /// where it is and returns without a goal set.
    /// </summary>
    public Unit Start()
    {
        motionPlanner.Start(ct);
        SetGoalsUntilStopped();
        return Unit.Default;
    }

    void SetGoalsUntilStopped()
    {
        PeriodicScheduler periodicScheduler = new(timeProvider, fatalErrorHandler);
        periodicScheduler.Run(
            SetGoalOnce, Duration.FromSeconds(SwayGoals.RenewalInterval.TotalSeconds), _loopCancelTokenSource.Token);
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

    void SetGoalOnce()
    {
        lock (_stopLock)
        {
            if (!_stopRequested)
                SetNextGoal();
        }
    }

    /// <summary>
    /// Until the body stands, sets the standing goal, due now, so the planner rises as fast as its lean rate allows.
    /// From then on, sets the next sway goal.
    /// </summary>
    void SetNextGoal()
    {
        _hasStoodUp |= motionPlanner.Status.AppliedLean.Exists(
            lean => (lean.Xyz.Z - Motion.StandingStill.Lean.Xyz.Z).Abs() <= StandingTolerance);
        if (_hasStoodUp)
            SetNextSwayGoal();
        else
            motionPlanner.Goal = timeProvider.ScheduleIn(Motion.StandingStill, TimeSpan.Zero);
    }

    /// <summary>
    /// Sets the sway goal again, renewing its twist toward the current target's body pose from the pose the planner
    /// reports; every 5 s, a new target with a random lean near standing within the measured reach budget, a random body
    /// pose near where the sway started and a random stance width near the default, whose lean arrives at the end of
    /// those 5 s.
    /// </summary>
    void SetNextSwayGoal()
    {
        var next = _goals.Next(timeProvider.GetUtcNow(), motionPlanner.Status.Pose);
        motionPlanner.Goal = next.Goal;
        if (next.IsNewTarget)
            WriteTarget(next.Target);
    }

    static void WriteTarget(SwayTarget target) =>
        Console.WriteLine(
            $"Goal lean: {target.Lean.Xyz}, rotation {target.Lean.Q.Angle.Revolutions:F3} rev; "
            + $"body: {target.BodyPose.Xyz}, turn {SwayStep.TurnOf(target.BodyPose).Revolutions:F3} rev; "
            + $"stance width {target.StanceRadius.Centimeters:F2} cm");
}
