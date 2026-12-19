using RobotDomain.Geometry;
using UnitsNet;

namespace Mayday.Domain.MotionPlanning.Internal.Gait;

/// <summary>What the walking core walks toward on one tick.</summary>
/// <param name="Twist">How fast the body should move; only x, y and yaw are used. Takes effect at once.</param>
/// <param name="Lean">The thorax's pose in the ground frame to reach.</param>
/// <param name="LeanArrivesIn">How long from this tick until <paramref name="Lean"/> should be reached.</param>
/// <param name="StanceWidth">The mean distance of the footprints from the thorax origin.</param>
public sealed record WalkingGoal(Twist Twist, Transform Lean, TimeSpan LeanArrivesIn, Length StanceWidth);
