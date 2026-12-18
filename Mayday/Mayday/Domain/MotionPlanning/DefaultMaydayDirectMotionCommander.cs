using RobotDomain.Geometry;
using RobotDomain.Time;

namespace Mayday.Domain.MotionPlanning;

/// <summary>
/// Passes direct posture and tip commands straight to a Mayday structure. Does not support
/// <see cref="MoveTipPositions"/>; subclasses may.
/// </summary>
/// <param name="structure">The structure the commands move.</param>
public class DefaultMaydayDirectMotionCommander(MaydayStructure structure) : MaydayDirectMotionCommander
{
    /// <summary>The structure the commands move.</summary>
    protected readonly MaydayStructure Structure = structure;

    public void SetPosture(Timed<MaydayStructurePosture> postureTimed) => Structure.SetPosture(postureTimed);

    public void SetPosture(Timed<MaydayLegPosture> postureTimed) => Structure.SetPostureForAllLegs(postureTimed);

    public void SetTipPositionsForLegs(Timed<MaydayStructureSet<Xyz>> tipPositionsTimed) =>
        Structure.MoveTipsTo(tipPositionsTimed);

    /// <summary>Always throws: this commander does not support moving tips by an offset.</summary>
    /// <exception cref="NotSupportedException">Always.</exception>
    public virtual void MoveTipPositions(Timed<MaydayStructureSet<Xyz>> tipDeltasTimed)
    {
        throw new NotSupportedException(
            "This direct motion commander does not support moving tip positions.");
    }
}
