using RobotDomain.Geometry;

namespace Mayday.Domain;

public interface LegPostureByPositionMap
{
    /// <summary>
    /// Get leg joint posture which results in the given tip position 
    /// </summary>
    /// <returns>Posture for tip position closest to current posture</returns>
    /// <exception cref="InvalidOperationException">If the tip position is unreachable</exception>
    MaydayLegPosture GetFor(Xyz tipPosition, MaydayLegPosture currentPosture);

    /// <summary>
    /// Whether the map holds postures for everything <see cref="GetFor"/> looks up for the given tip position, so
    /// that <see cref="GetFor"/> never falls back to the current posture for it. When false, it may fall back, fully
    /// or partly. Depends on the map only, not on any leg's current posture.
    /// </summary>
    bool Covers(Xyz tipPosition);
}
