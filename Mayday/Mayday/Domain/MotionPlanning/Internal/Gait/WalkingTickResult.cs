using RobotDomain.Geometry;

namespace Mayday.Domain.MotionPlanning.Internal.Gait;

/// <summary>The outcome of one tick of the walking core.</summary>
/// <param name="State">The state to pass to the next tick.</param>
/// <param name="ThoraxFrameTargets">Where each tip should be at the end of the coming tick, in the thorax frame.</param>
/// <param name="Status">What the tick did.</param>
public sealed record WalkingTickResult(
    WalkingState State, MaydayStructureSet<Xyz> ThoraxFrameTargets, CoreStatus Status);
