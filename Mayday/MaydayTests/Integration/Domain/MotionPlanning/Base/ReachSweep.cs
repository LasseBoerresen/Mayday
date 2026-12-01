using Mayday.Domain;
using Mayday.Domain.Components;
using Mayday.Domain.Internal;
using Mayday.Domain.MotionPlanning;
using RobotDomain.Geometry;
using RobotDomain.Structures;
using UnitsNet;
using MaydayTestObjectMother = MaydayTests.Integration.Domain.Base.TestObjectMother;

namespace MaydayTests.Integration.Domain.MotionPlanning.Base;

/// <summary>
/// Checks which legs can reach their footprints for a motion, by asking the robot's default posture map whether it
/// covers each leg's tip target. Moves no joints, so the answer does not depend on where the legs were before.
/// </summary>
internal static class ReachSweep
{
    static readonly LegPostureByPositionMap LeftLegMap = MaydayTestObjectMother.DefaultLegPostureByPositionMap;

    // Right legs look up the left-leg map mirrored in Y, as MaydayLegFactory gives it to them (ADR 0013).
    static readonly LegPostureByPositionMap RightLegMap = new MirroredInYLegPostureByPositionMap(LeftLegMap);

    /// <summary>The legs whose map does not cover their tip target for the motion, as <c>SetStance</c> computes it.</summary>
    internal static IReadOnlyList<MaydayLegId> UncoveredLegs(Motion motion) =>
        MaydayLegId.AllLegIds
            .Where(legId => !MapFor(legId).Covers(
                Stance.GetTipPositionInThoraxFrameFor(legId, motion).ViewedFrom(legId)))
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

    static LegPostureByPositionMap MapFor(MaydayLegId legId) => legId.Side == Side.Left ? LeftLegMap : RightLegMap;
}
