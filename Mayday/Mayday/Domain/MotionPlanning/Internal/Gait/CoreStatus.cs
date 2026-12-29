using LanguageExt;
using RobotDomain.Geometry;
using Length = UnitsNet.Length;

namespace Mayday.Domain.MotionPlanning.Internal.Gait;

/// <summary>What the walking core did on one tick; the planner adds what only it knows.</summary>
/// <param name="IsIdle">No goal, every foot down and the twist ramp at rest at zero twist.</param>
/// <param name="AchievedTwist">The ramp's twist this tick, which the grounded feet moved by.</param>
/// <param name="TwistClamped">The goal's twist was scaled down to the fastest the body may walk and turn, or to zero for a low body.</param>
/// <param name="AppliedLean">The lean the targets were sent with.</param>
/// <param name="LeanHeld">The lean was held this tick, short of its goal, to keep the feet in reach and stable.</param>
/// <param name="AppliedStanceWidth">
/// The stance width the footprints were set by: the goal's, clamped to <see cref="WalkingParameters.StanceWidthRange"/>
/// and, for a low body, at least <see cref="WalkingParameters.LowStanceWidth"/>; none without a goal.
/// </param>
/// <param name="WidthClamped">The goal's stance width lay outside <see cref="WalkingParameters.StanceWidthRange"/>.</param>
/// <param name="BodySpeedFactor">The share of the commanded twist the feet allow the next tick, from 0 to 1.</param>
/// <param name="LimitingLeg">The leg that set the body-speed factor; none when nothing slowed the body.</param>
/// <param name="Legs">Each leg's state after the tick.</param>
/// <param name="PostureLookups">How many posture lookups the tick made.</param>
public sealed record CoreStatus(
    bool IsIdle,
    Twist AchievedTwist,
    bool TwistClamped,
    Transform AppliedLean,
    bool LeanHeld,
    Option<Length> AppliedStanceWidth,
    bool WidthClamped,
    double BodySpeedFactor,
    Option<MaydayLegId> LimitingLeg,
    MaydayStructureSet<MaydayPlannerStatus.LegStatus> Legs,
    int PostureLookups);
