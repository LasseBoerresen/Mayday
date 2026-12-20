using Mayday.Domain.MotionPlanning;
using RobotDomain.Geometry;
using RobotDomain.Time;
using UnitsNet;

namespace Mayday.Behaviors.Internal;

/// <summary>
/// The sway behavior's goals, one per <see cref="RenewalInterval"/>: every <see cref="Period"/> a new sway target, and
/// in between the same target with a twist renewed from where the body is now.
/// </summary>
/// <param name="random">The generator every target is drawn from; the same seed gives the same targets.</param>
/// <param name="budget">The reach budget each target's lean is drawn within.</param>
public sealed class SwayGoals(Random random, ReachBudget budget)
{
    /// <summary>How long each sway target lasts: its lean arrives at the end of it, when the next target is drawn.</summary>
    public static readonly TimeSpan Period = TimeSpan.FromSeconds(5);

    /// <summary>
    /// How often the goal is set again, renewing its twist well within the planner's goal timeout of 0.5 s.
    /// </summary>
    public static readonly TimeSpan RenewalInterval = TimeSpan.FromSeconds(0.25);

    Timed<SwayTarget>? _target;

    /// <summary>
    /// The goal to set at <paramref name="now"/> for a body at <paramref name="pose"/>, relative to where the sway
    /// started. On the first call, and from half a <see cref="RenewalInterval"/> before the current target's arrival
    /// on, it draws a new target arriving one <see cref="Period"/> from now: a lean
    /// (<see cref="SwayStep.RandomTarget"/>), a body pose (<see cref="SwayStep.RandomBodyPose"/>) and a stance width
    /// (<see cref="SwayStep.RandomStanceRadius"/>). The goal holds the target's lean and stance width, arrives with
    /// the target and carries the twist toward its body pose (<see cref="SwayStep.TwistToward"/>).
    /// </summary>
    public SwayGoal Next(DateTimeOffset now, Transform pose)
    {
        // Half an interval early, so a renewal that comes a little before the arrival, on a real clock, still draws the
        // next target instead of renewing an old one for a whole extra interval.
        var isNewTarget = _target is null || now >= _target.ArrivalTime - RenewalInterval / 2;
        if (isNewTarget)
            _target = new Timed<SwayTarget>(
                now + Period,
                now,
                new SwayTarget(
                    SwayStep.RandomTarget(random, budget),
                    SwayStep.RandomBodyPose(random),
                    SwayStep.RandomStanceRadius(random)));

        var target = _target!;
        var motion = new Motion(
            SwayStep.TwistToward(pose, target.Target.BodyPose), target.Target.Lean, target.Target.StanceRadius);
        return new SwayGoal(new Timed<Motion>(target.ArrivalTime, now, motion), target.Target, isNewTarget);
    }
}

/// <summary>Where one sway period takes the robot.</summary>
/// <param name="Lean">The thorax's lean over the ground.</param>
/// <param name="BodyPose">The body's pose on the ground, relative to where the sway started.</param>
/// <param name="StanceRadius">The stance width.</param>
public sealed record SwayTarget(Transform Lean, Transform BodyPose, Length StanceRadius);

/// <summary>A goal of <see cref="SwayGoals.Next"/>.</summary>
/// <param name="Goal">The goal to set on the planner.</param>
/// <param name="Target">The sway target it walks toward.</param>
/// <param name="IsNewTarget">Whether the target was drawn by this call.</param>
public sealed record SwayGoal(Timed<Motion> Goal, SwayTarget Target, bool IsNewTarget);
