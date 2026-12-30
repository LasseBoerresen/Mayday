using LanguageExt;
using Mayday.Behaviors.Internal;
using Mayday.Domain;
using Mayday.Domain.MotionPlanning;
using RobotDomain.Behavior;
using RobotDomain.Time;

namespace Mayday.Behaviors;

public class SwayBehaviorController(
    MaydayMotionPlanner motionPlanner,
    CancellationToken ct,
    TimeProvider timeProvider,
    FatalErrorHandler fatalErrorHandler) 
    : BehaviorController
{
    readonly SwayGoals _goals = new(new Random(), ReachBudget.Measured);

    readonly PlannerGoalLoop _loop = new(motionPlanner, ct, timeProvider, fatalErrorHandler);

    bool _hasStoodUp;
    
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
        _loop.Run(NextGoal, SwayGoals.RenewalInterval);
        return Unit.Default;
    }

    /// <summary>
    /// Clears the planner's goal, so no further lean or twist is planned, ends the sway loop, and completes once the
    /// planner is idle, with every foot down and the body at rest, or when <paramref name="deadline"/> is cancelled,
    /// whichever comes first; it never fails because of the deadline. It does not wait for <see cref="Start"/>, which
    /// returns up to one 0.25 s renewal later. The planner keeps running until the robot cancels <c>ct</c>.
    /// </summary>
    public Task StopAsync(CancellationToken deadline) => _loop.StopAsync(deadline);

    /// <summary>
    /// Until the body stands, the standing goal, due now, so the planner rises as fast as its lean rate allows.
    /// From then on, the next sway goal.
    /// </summary>
    Option<Timed<Motion>> NextGoal() =>
        HasStoodUp()
            ? NextSwayGoal()
            : timeProvider.ScheduleIn(Motion.StandingStill, TimeSpan.Zero);

    // Stays true once it has stood, however low a later lean is.
    bool HasStoodUp() => _hasStoodUp |= motionPlanner.Status.HasReachedHeightOf(Motion.StandingStill);

    static void WriteTarget(SwayTarget target) =>
        Console.WriteLine(
            $"Goal lean: {target.Lean.Xyz}, rotation {target.Lean.Q.Angle.Revolutions:F3} rev; "
            + $"body: {target.BodyPose.Xyz}, turn {SwayStep.TurnOf(target.BodyPose).Revolutions:F3} rev; "
            + $"stance width {target.StanceRadius.Centimeters:F2} cm");

    /// <summary>
    /// The sway goal again, its twist renewed toward the current target's body pose from the pose the planner
    /// reports; every 5 s, a new target with a random lean near standing within the measured reach budget, a random body
    /// pose near where the sway started and a random stance width near the default, whose lean arrives at the end of
    /// those 5 s.
    /// </summary>
    Timed<Motion> NextSwayGoal()
    {
        var next = _goals.Next(timeProvider.GetUtcNow(), motionPlanner.Status.Pose);
        if (next.IsNewTarget)
            WriteTarget(next.Target);

        return next.Goal;
    }
}
