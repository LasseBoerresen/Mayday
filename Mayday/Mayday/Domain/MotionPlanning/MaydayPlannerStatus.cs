using LanguageExt;
using RobotDomain.Geometry;
using UnitsNet;
using static LanguageExt.Prelude;
using Length = UnitsNet.Length;

namespace Mayday.Domain.MotionPlanning;

/// <summary>
/// What a <see cref="MaydayMotionPlanner"/> did on its latest tick: a read-only report, replaced as a whole each
/// tick. The planner never reads it to decide how to walk; callers may wait for <see cref="IsIdle"/> and steer by
/// <see cref="Pose"/>.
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
/// <param name="TwistClamped">
/// The goal's twist was scaled down to <see cref="WalkingParameters.MaxSpeed"/> and
/// <see cref="WalkingParameters.MaxTurnRate"/>, or replaced by zero because the body is low
/// (<see cref="WalkingParameters.LowBodyHeight"/>).
/// </param>
/// <param name="TimedOut">The goal was not renewed in time, so a twist other than zero was replaced by zero.</param>
/// <param name="CommandedLean">The goal's lean, after the reach clamp; none without a goal.</param>
/// <param name="AppliedLean">
/// The lean sent this tick; none until the planner takes over, and again from when a goal is set on a planner that
/// turned idle until it takes over afresh.
/// </param>
/// <param name="LeanHeld">
/// The lean was held this tick, short of its goal, because a further step would have left a foot out of reach or no
/// leg room to lift.
/// </param>
/// <param name="CommandedStanceWidth">The goal's stance width; none without a goal.</param>
/// <param name="AppliedStanceWidth">
/// The stance width the feet step to: the goal's, clamped to <see cref="WalkingParameters.StanceWidthRange"/>, or
/// <see cref="WalkingParameters.LowStanceWidth"/> if that is wider while the body is low or going there, or walks below
/// <see cref="WalkingParameters.LowWalkingHeight"/>; none without a goal, and before the first tick with one.
/// </param>
/// <param name="WidthClamped">
/// The goal's stance width lay outside <see cref="WalkingParameters.StanceWidthRange"/>, so the feet step to the
/// nearest end of it.
/// </param>
/// <param name="BodySpeedFactor">
/// The share of the commanded twist, from 0 to 1, the grounded feet allow the body to move at next tick.
/// </param>
/// <param name="LimitedBy">What set the body-speed factor below 1.</param>
/// <param name="LimitingLeg">The leg that set the body-speed factor; none when nothing slowed the body.</param>
/// <param name="Legs">Each leg's state after this tick; none before the first tick.</param>
/// <param name="Pose">
/// Where the body is, summed from the achieved twist since the planner last took over from idle, relative to where it
/// was then: a shift along the ground and a turn about the vertical. It drifts with foot slip, which it cannot see, so
/// it suits reporting, and steering that only has to stay near where the body was, as sway does.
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
    bool LeanHeld,
    Option<Length> CommandedStanceWidth,
    Option<Length> AppliedStanceWidth,
    bool WidthClamped,
    double BodySpeedFactor,
    MaydayPlannerStatus.Limit LimitedBy,
    Option<MaydayLegId> LimitingLeg,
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
        LeanHeld: false,
        CommandedStanceWidth: None,
        AppliedStanceWidth: None,
        WidthClamped: false,
        BodySpeedFactor: 1,
        LimitedBy: Limit.None,
        LimitingLeg: None,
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

    /// <summary>What slowed the body below the commanded twist.</summary>
    public enum Limit
    {
        /// <summary>Nothing: the body may move at the whole commanded twist.</summary>
        None,

        /// <summary>A grounded foot nears the edge of its leg's hard region.</summary>
        Reach,
    }

    /// <summary>Why a leg that wanted to lift this tick did not.</summary>
    public enum Block
    {
        /// <summary>It lifted, or did not want to.</summary>
        None,

        /// <summary>A neighbouring leg was in the air.</summary>
        Neighbour,

        /// <summary>As many legs as allowed were already in the air.</summary>
        LegsInAir,

        /// <summary>
        /// Without it, the centre of mass would come nearer than <see cref="WalkingParameters.StabilityMargin"/> to
        /// the edge of the other grounded feet's support area during its swing.
        /// </summary>
        Stability,

        /// <summary>Its swing would leave the leg's hard region, or never land in it.</summary>
        SwingReach,

        /// <summary>Even its longest swing would turn a joint faster than the joint speed limit allows.</summary>
        SwingJointSpeed,

        /// <summary>Even its shortest step would come too near another leg.</summary>
        LegClearance,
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
    /// Its target this tick lay outside its leg's hard region; it was sent anyway. So does a foot the planner took over
    /// outside it, until it has stepped in; any other only through a bug.
    /// </param>
    public sealed record LegStatus(
        Phase Phase,
        Xyz GroundPosition,
        Length RemainingTravel,
        double SwingProgress,
        Block BlockedBy,
        bool OutsideHardRegion);
}
