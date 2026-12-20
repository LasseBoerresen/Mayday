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
    // The footprints' layout: each leg's footprint at the centre of the largest step disc in the leg's share of its
    // coverage on the default posture map, with the ground 0.08 m below the thorax (knowledge/findings/leg-step-room.md),
    // in the ground frame. Standing and walking share this layout, scaled to the stance width.
    static readonly Dictionary<MaydayLegId, Xyz> FootprintLayout = new()
    {
        [MaydayLegId.LeftFront] = new Xyz(0.195, 0.185, 0),
        [MaydayLegId.LeftCenter] = new Xyz(0, 0.265, 0),
        [MaydayLegId.LeftBack] = new Xyz(-0.195, 0.185, 0),
        [MaydayLegId.RightFront] = new Xyz(0.195, -0.185, 0),
        [MaydayLegId.RightCenter] = new Xyz(0, -0.265, 0),
        [MaydayLegId.RightBack] = new Xyz(-0.195, -0.185, 0),
    };

    // The layout's own width, about 0.2675 m: the mean distance of its footprints from the thorax origin.
    static readonly Length LayoutRadius = Length.FromMeters(FootprintLayout.Values.Average(f => f.Length.Meters));

    /// <summary>
    /// The stance width Mayday stands and walks at, 0.215 m: narrow enough that the body's weight puts only a short
    /// lever on each femur and tibia, with every foot still in its leg's room to step.
    /// </summary>
    // MAY-167: at the layout's 0.2675 m, 0.08 m tall, the femurs held the weight on a 0.13 m lever and the tibias on
    // 0.078 m, and the servos failed while standing still. At 0.215 m, 0.12 m tall, the femurs' lever is at most
    // 0.080 m and the tibias' 0.009 m, measured on echo (StanceLeverTests). Narrower, the walking tests fail: at
    // 0.21 m a foot lifts again right after landing, and narrower still the swings leave the hard regions.
    public static Length DefaultStanceRadius { get; } = Length.FromMeters(0.215);

    /// <summary>
    /// Where the given leg is supposed to stand on the ground, for the given stance width: the leg's footprint in
    /// the fixed layout, scaled about the thorax origin so the footprints' mean distance from the thorax origin is
    /// <paramref name="stanceRadius"/>. On the ground plane, z = 0.
    /// </summary>
    /// <remarks>
    /// The layout is fixed in the thorax frame, not derived from the coxa motor mounts, so re-measuring the mount
    /// geometry does not move the footprints.
    /// </remarks>
    public static Xyz GetFootprintInGroundFrameFor(MaydayLegId legId, Length stanceRadius) =>
        FootprintLayout[legId] * (stanceRadius / LayoutRadius);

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
