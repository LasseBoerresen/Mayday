using Mayday.Domain;
using Mayday.Domain.Components;
using Mayday.Domain.MotionPlanning;
using Mayday.Domain.MotionPlanning.Internal.Gait;
using RobotDomain.Geometry;
using UnitsNet;
using MaydayTestObjectMother = MaydayTests.Integration.Domain.Base.TestObjectMother;

namespace MaydayTests.Integration.Domain.MotionPlanning.Base;

/// <summary>
/// Checks which legs can reach their footprints for a motion, against the robot's default posture map: whether the
/// map covers each leg's tip target, and whether the target lies in the leg's hard region of <see cref="LegRegions"/>.
/// Moves no joints, so the answer does not depend on where the legs were before.
/// </summary>
internal static class ReachSweep
{
    static readonly LegPostureByPositionMap LeftLegMap = MaydayTestObjectMother.DefaultLegPostureByPositionMap;

    static readonly LegRegions Regions =
        LegRegions.For(new PostureMapLegReach(MaydayTestObjectMother.DefaultLegPostureByPositionMap));

    /// <summary>The legs whose map does not cover their tip target for the motion, as <see cref="Stance"/> places it.</summary>
    internal static IReadOnlyList<MaydayLegId> UncoveredLegs(Motion motion) =>
        MaydayLegId.AllLegIds
            .Where(legId => !MapFor(legId).Covers(
                Stance.GetTipPositionInThoraxFrameFor(legId, motion).ViewedFrom(legId)))
            .ToList();

    /// <summary>
    /// The legs whose tip target for the motion, as <see cref="Stance"/> places it, lies outside their hard region.
    /// </summary>
    internal static IReadOnlyList<MaydayLegId> LegsOutsideHardRegion(Motion motion) =>
        MaydayLegId.AllLegIds
            .Where(legId => !Regions.InHard(
                legId, Stance.GetTipPositionInThoraxFrameFor(legId, motion).ViewedFrom(legId)))
            .ToList();

    /// <summary>The height above the ground of the lowest leg mount, for the motion's lean.</summary>
    internal static Length LowestMountHeight(Motion motion) =>
        MaydayLegId.AllLegIds
            .Select(legId => (motion.Lean + Thorax.TransformFor(legId)).Xyz.Z)
            .Min();

    /// <summary>A motion standing still at its stance radius, with the lean rotated and shifted from its centre.</summary>
    internal static Motion StandingStillLeaned(Q rotation, Xyz shift) =>
        Motion.StandingStill with
        {
            Lean = new Transform(Motion.StandingStill.Lean.Xyz + shift, rotation),
        };

    // Each leg looks up the left-leg map as MaydayLegFactory gives it, mirrored in Y for right legs (ADR 0013).
    static LegPostureByPositionMap MapFor(MaydayLegId legId) =>
        MirroredInYLegPostureByPositionMap.ForLeg(legId, LeftLegMap);
}
