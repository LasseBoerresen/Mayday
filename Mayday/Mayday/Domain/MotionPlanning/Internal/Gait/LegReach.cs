using RobotDomain.Geometry;
using UnitsNet;

namespace Mayday.Domain.MotionPlanning.Internal.Gait;

/// <summary>
/// What the walking core may ask about where a leg reaches: whether a tip position, in the leg's own frame, has
/// postures to reach it, and which. The core's only view of the posture map, so it can be tested with a fake.
/// </summary>
public interface LegReach
{
    /// <summary>
    /// The lowest femur angle a posture may have: a femur folded further down can hit the body
    /// (knowledge/root-causes/rear-femur-hits-body.md).
    /// </summary>
    static readonly Angle LowestSafeFemurAngle = Angle.FromRevolutions(-0.25);

    /// <summary>
    /// Whether <see cref="PostureFor"/> has postures for <paramref name="legFrameTip"/> and never falls back to the
    /// starting posture for it. Depends on the tip only, not on any posture.
    /// </summary>
    bool Covers(MaydayLegId legId, Xyz legFrameTip);

    /// <summary>
    /// The posture that puts the leg's tip at <paramref name="legFrameTip"/>, in the leg's own frame, chosen
    /// starting from <paramref name="startingPosture"/>, with its femur at <see cref="LowestSafeFemurAngle"/> or
    /// above wherever the tip can be reached that way.
    /// </summary>
    MaydayLegPosture PostureFor(MaydayLegId legId, Xyz legFrameTip, MaydayLegPosture startingPosture);
}
