using RobotDomain.Geometry;

namespace Mayday.Domain.MotionPlanning.Internal.Gait;

/// <summary>What the walking core did on one tick; the planner adds what only it knows.</summary>
/// <param name="IsIdle">No goal, every foot down and the twist ramp at rest at zero twist.</param>
/// <param name="AchievedTwist">The ramp's twist this tick, which the grounded feet moved by.</param>
/// <param name="TwistClamped">The goal's twist was scaled down before it was ramped to.</param>
/// <param name="AppliedLean">The lean the targets were sent with.</param>
/// <param name="Legs">Each leg's state after the tick.</param>
/// <param name="PostureLookups">How many posture lookups the tick made.</param>
public sealed record CoreStatus(
    bool IsIdle,
    Twist AchievedTwist,
    bool TwistClamped,
    Transform AppliedLean,
    MaydayStructureSet<MaydayPlannerStatus.LegStatus> Legs,
    int PostureLookups);
