using RobotDomain.Geometry;

namespace Mayday.Domain.MotionPlanning.Internal.Gait;

/// <summary>
/// The <see cref="LegReach"/> of a posture map built for a left leg: each leg looks its postures up in that map as
/// <see cref="MirroredInYLegPostureByPositionMap.ForLeg"/> gives it, mirrored in Y for right legs.
/// </summary>
public sealed class PostureMapLegReach(LegPostureByPositionMap leftLegMap) : LegReach
{
    readonly Dictionary<MaydayLegId, LegPostureByPositionMap> _maps =
        MaydayLegId.AllLegIds.ToDictionary(l => l, l => MirroredInYLegPostureByPositionMap.ForLeg(l, leftLegMap));

    /// <summary>The posture map built for a left leg, which every leg looks its postures up in.</summary>
    public LegPostureByPositionMap LeftLegMap => leftLegMap;

    /// <inheritdoc />
    public bool Covers(MaydayLegId legId, Xyz legFrameTip) => _maps[legId].Covers(legFrameTip);

    /// <inheritdoc />
    /// <remarks>
    /// The map's posture closest to <paramref name="startingPosture"/>, unless its femur is folded below
    /// <see cref="LegReach.LowestSafeFemurAngle"/>: then the one closest to <see cref="MaydayLegPosture.Standing"/>.
    /// </remarks>
    public MaydayLegPosture PostureFor(MaydayLegId legId, Xyz legFrameTip, MaydayLegPosture startingPosture)
    {
        // A cell can hold a second, folded configuration, which a lookup starting from a folded posture returns. The
        // posture from Standing is the one coverage is measured with, so coverage and walking agree.
        var map = _maps[legId];
        var posture = map.GetFor(legFrameTip, startingPosture);

        return posture.FemurAngle >= LegReach.LowestSafeFemurAngle
            ? posture
            : map.GetFor(legFrameTip, MaydayLegPosture.Standing);
    }
}
