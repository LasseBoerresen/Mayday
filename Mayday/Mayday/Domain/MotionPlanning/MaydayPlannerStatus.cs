using LanguageExt;
using RobotDomain.Geometry;
using UnitsNet;
using static LanguageExt.Prelude;
using Length = UnitsNet.Length;

namespace Mayday.Domain.MotionPlanning;

/// <summary>
/// What a <see cref="MaydayMotionPlanner"/> did on its latest tick: a read-only report, replaced as a whole each
/// tick. Nothing reads it to decide how to walk, except that callers may wait for <see cref="IsIdle"/>.
/// </summary>
/// <param name="IsIdle">
/// No goal, every foot down and the body at rest: the planner sends nothing, and direct commands may move the legs.
/// Setting a goal clears it at once.
/// </param>
/// <param name="IsSeeding">
/// A goal is set but the planner waits for the legs' commanded goals to arrive before it takes over.
/// </param>
/// <param name="CommandedTwist">The goal's twist as set; none without a goal.</param>
/// <param name="AchievedTwist">How fast the body moved this tick; zero while idle or seeding.</param>
/// <param name="TwistClamped">The goal's twist was scaled down to what the gait allows.</param>
/// <param name="TimedOut">The goal was not renewed in time, so a twist other than zero was replaced by zero.</param>
/// <param name="CommandedLean">The goal's lean, after the reach clamp; none without a goal.</param>
/// <param name="AppliedLean">The lean sent this tick; none before the first tick.</param>
/// <param name="CommandedStanceWidth">The goal's stance width; none without a goal.</param>
/// <param name="Legs">Each leg's state after this tick; none before the first tick.</param>
/// <param name="Pose">
/// Where the body is, summed from the achieved twist since the planner last took over from idle. It drifts with
/// foot slip and is for reporting only.
/// </param>
/// <param name="TickDuration">How long this tick's computation took.</param>
/// <param name="PostureLookups">How many posture lookups this tick made.</param>
public sealed record MaydayPlannerStatus(
    bool IsIdle,
    bool IsSeeding,
    Option<Twist> CommandedTwist,
    Twist AchievedTwist,
    bool TwistClamped,
    bool TimedOut,
    Option<Transform> CommandedLean,
    Option<Transform> AppliedLean,
    Option<Length> CommandedStanceWidth,
    Option<MaydayStructureSet<MaydayPlannerStatus.LegStatus>> Legs,
    Transform Pose,
    TimeSpan TickDuration,
    int PostureLookups)
{
    /// <summary>The status of a planner that has not ticked: idle, with nothing commanded or applied.</summary>
    public static MaydayPlannerStatus Idle { get; } = new(
        IsIdle: true,
        IsSeeding: false,
        CommandedTwist: None,
        AchievedTwist: Twist.Zero,
        TwistClamped: false,
        TimedOut: false,
        CommandedLean: None,
        AppliedLean: None,
        CommandedStanceWidth: None,
        Legs: None,
        Pose: Transform.Zero,
        TickDuration: TimeSpan.Zero,
        PostureLookups: 0);

    /// <summary>Whether a foot is on the ground or in the air.</summary>
    public enum Phase
    {
        /// <summary>On the ground, holding the robot up.</summary>
        Grounded,

        /// <summary>In the air, on its way to a new spot.</summary>
        Swinging,
    }

    /// <summary>Why a leg that wanted to lift this tick did not.</summary>
    public enum Block
    {
        /// <summary>It lifted, or did not want to.</summary>
        None,

        /// <summary>As many legs as allowed were already in the air.</summary>
        LegsInAir,

        /// <summary>Its swing would leave the leg's hard region.</summary>
        SwingReach,

        /// <summary>Even its longest swing would turn a joint faster than the joint speed limit allows.</summary>
        SwingJointSpeed,
    }

    /// <summary>One leg's state after a tick.</summary>
    /// <param name="Phase">Whether the foot is on the ground or in the air.</param>
    /// <param name="GroundPosition">Where the foot is, in the ground frame; above z = 0 while it swings.</param>
    /// <param name="RemainingTravel">
    /// How far a grounded foot can still drift before it leaves its leg's soft region; zero while it swings.
    /// </param>
    /// <param name="SwingProgress">The share of its swing done, from 0 to 1; zero while grounded.</param>
    /// <param name="BlockedBy">Why it did not lift this tick, if it wanted to.</param>
    /// <param name="OutsideHardRegion">
    /// Its target this tick lay outside its leg's hard region, which only a bug causes; it was sent anyway.
    /// </param>
    public sealed record LegStatus(
        Phase Phase,
        Xyz GroundPosition,
        Length RemainingTravel,
        double SwingProgress,
        Block BlockedBy,
        bool OutsideHardRegion);
}
