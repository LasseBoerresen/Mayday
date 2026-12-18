using RobotDomain.Geometry;
using RobotDomain.Structures;

namespace Mayday.Domain;

/// <summary>
/// A <see cref="LegPostureByPositionMap"/> for a leg that is the mirror image, in Y of its own frame, of the leg the
/// wrapped map was built for: it returns the wrapped map's posture for the tip position mirrored in Y.
/// </summary>
public class MirroredInYLegPostureByPositionMap(LegPostureByPositionMap map) : LegPostureByPositionMap
{
    /// <summary>
    /// The map a leg looks its postures up in, given the map built for a left leg: that map itself for a leg whose
    /// coxa turns forward, as a left leg's does, and that map mirrored in Y for a leg whose coxa is reversed, the
    /// mirror image of a left leg (ADR 0013).
    /// </summary>
    public static LegPostureByPositionMap ForLeg(MaydayLegId legId, LegPostureByPositionMap leftLegMap) =>
        MaydayLegFactory.CoxaRotationDirectionFor(legId) == RotationDirection.Forward
            ? leftLegMap
            : new MirroredInYLegPostureByPositionMap(leftLegMap);

    /// <inheritdoc />
    public MaydayLegPosture GetFor(Xyz tipPosition, MaydayLegPosture currentPosture)
    {
        // The current posture needs no mirroring: the same joint values place the mirrored leg's tip at the mirror of
        // where they place the original leg's tip, so closeness between postures is unchanged.
        return map.GetFor(tipPosition with { Y = -tipPosition.Y }, currentPosture);
    }

    /// <inheritdoc />
    public bool Covers(Xyz tipPosition) => map.Covers(tipPosition with { Y = -tipPosition.Y });
}
