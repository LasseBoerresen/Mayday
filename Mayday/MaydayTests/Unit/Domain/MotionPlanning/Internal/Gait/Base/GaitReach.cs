using Mayday.Domain;
using Mayday.Domain.MotionPlanning.Internal.Gait;
using RobotDomain.Geometry;

namespace MaydayTests.Unit.Domain.MotionPlanning.Internal.Gait.Base;

/// <summary>
/// A fake reach: every leg reaches a box in its own frame, from 6 cm to 28 cm out, 12 cm to either side and from
/// 15 cm below the mount up to it; the footprints stand about 16 cm out and 8 cm below. Its postures turn the coxa and
/// tibia one revolution per metre the tip moves sideways and up, so a swing turns them in proportion to its speed.
/// </summary>
sealed class GaitReach : LegReach
{
    /// <summary>The regions of this reach, built once.</summary>
    public static readonly LegRegions Regions = LegRegions.Build(new GaitReach());

    public bool Covers(MaydayLegId legId, Xyz legFrameTip) =>
        legFrameTip.X.Meters is >= 0.06 and <= 0.28
        && Math.Abs(legFrameTip.Y.Meters) <= 0.12
        && legFrameTip.Z.Meters is >= -0.15 and <= 0.0;

    public MaydayLegPosture PostureFor(MaydayLegId legId, Xyz legFrameTip, MaydayLegPosture startingPosture) =>
        MaydayLegPosture.FromRevolutions(legFrameTip.Y.Meters, 0, legFrameTip.Z.Meters);
}
