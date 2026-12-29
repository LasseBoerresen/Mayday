using Mayday.Domain.Components;
using RobotDomain.Geometry;

namespace Mayday.Domain.MotionPlanning.Internal.Gait;

/// <summary>
/// Ground points seen from a leg: the frame <see cref="LegRegions"/> and <see cref="LegReach"/> are asked in.
/// </summary>
public static class LegFrame
{
    /// <summary>
    /// Views ground-frame points in the frame of <paramref name="legId"/>, the thorax at <paramref name="lean"/> in the
    /// ground frame. Make one view for all the points seen from the same leg and lean.
    /// </summary>
    public static Func<Xyz, Xyz> ViewOf(MaydayLegId legId, Transform lean)
    {
        // The thorax frame point is the ground point less the lean, as Stance places tips; then it is seen from the leg.
        // The lean is inverted once, not per point: a tick views a few hundred points.
        var toThorax = Q.Inverse(lean.Q);
        var toLeg = Thorax.XyzViewedAs(legId);
        return groundPoint => toLeg(toThorax.Rotate(groundPoint - lean.Xyz));
    }
}
