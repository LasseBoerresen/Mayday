using RobotDomain.Geometry;
using UnitsNet;

namespace Mayday.Domain.MotionPlanning;

/// <summary>
/// Pure geometry for the static part of a motion, meaning the stance width and
/// the lean, but not the twist, which represents movement away from one spot.
/// </summary>
/// <remarks>
/// Ground is assumed flat and is defined as z = 0 in the ground frame. That
/// makes the tip positions a direct function of the goal motion, so no ground
/// plane estimation or per leg clearance measurement is needed.
/// </remarks>
public static class Stance
{
    // Each leg's footprint at the default stance width, in the ground frame: the centre of the largest step disc in
    // the leg's share of its coverage on the default posture map, at the standing lean
    // (knowledge/findings/leg-step-room.md). Standing and walking share this layout.
    static readonly Dictionary<MaydayLegId, Xyz> DefaultFootprints = new()
    {
        [MaydayLegId.LeftFront] = new Xyz(0.195, 0.185, 0),
        [MaydayLegId.LeftCenter] = new Xyz(0, 0.265, 0),
        [MaydayLegId.LeftBack] = new Xyz(-0.195, 0.185, 0),
        [MaydayLegId.RightFront] = new Xyz(0.195, -0.185, 0),
        [MaydayLegId.RightCenter] = new Xyz(0, -0.265, 0),
        [MaydayLegId.RightBack] = new Xyz(-0.195, -0.185, 0),
    };

    /// <summary>
    /// The stance width at which every leg stands at the centre of its room to step: the mean distance of the
    /// default footprints from the thorax origin.
    /// </summary>
    public static Length DefaultStanceRadius { get; } =
        Length.FromMeters(DefaultFootprints.Values.Average(f => f.Length.Meters));

    /// <summary>
    /// Where the given leg is supposed to stand on the ground, for the given stance width: the leg's default
    /// footprint scaled about the thorax origin by <paramref name="stanceRadius"/> over
    /// <see cref="DefaultStanceRadius"/>, so the footprints' mean distance from the thorax origin is
    /// <paramref name="stanceRadius"/>. On the ground plane, z = 0.
    /// </summary>
    /// <remarks>
    /// The layout is fixed in the thorax frame, not derived from the coxa motor mounts, so re-measuring the mount
    /// geometry does not move the footprints.
    /// </remarks>
    public static Xyz GetFootprintInGroundFrameFor(MaydayLegId legId, Length stanceRadius) =>
        DefaultFootprints[legId] * (stanceRadius / DefaultStanceRadius);

    /// <summary>
    /// The thorax frame position of the tip of the given leg, for the footprint
    /// and thorax pose described by the motion.
    /// </summary>
    public static Xyz GetTipPositionInThoraxFrameFor(MaydayLegId legId, Motion motion)
    {
        var footprint = GetFootprintInGroundFrameFor(legId, motion.StanceRadius);

        // Subtracting the lean expresses the footprint relative to the leaned
        // thorax, which includes rotating it into the thorax frame.
        return (Transform.FromXyz(footprint) - motion.Lean).Xyz;
    }

    /// <summary>
    /// The thorax frame tip positions of all legs, for the given motion.
    /// </summary>
    public static MaydayStructureSet<Xyz> GetTipPositionsInThoraxFrameFor(Motion motion)
    {
        return MaydayLegId.AllLegIds
            .ToDictionary(
                legId => legId,
                legId => GetTipPositionInThoraxFrameFor(legId, motion))
            .ToMaydayStructureSet();
    }
}
