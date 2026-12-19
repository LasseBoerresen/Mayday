using RobotDomain.Geometry;
using RobotDomain.Time;

namespace Mayday.Domain.MotionPlanning;

/// <summary>
/// Passes direct posture and tip commands straight to a Mayday structure, while the robot's planner is idle: the
/// planner owns the feet while it walks, so every command is refused until its status is idle. Does not support
/// <see cref="MoveTipPositions"/>; subclasses may.
/// </summary>
/// <param name="structure">The structure the commands move.</param>
/// <param name="planner">The robot's planner, which must be idle for a command to move the structure.</param>
public class DefaultMaydayDirectMotionCommander(MaydayStructure structure, MaydayMotionPlanner planner)
    : MaydayDirectMotionCommander
{
    /// <summary>The structure the commands move.</summary>
    protected readonly MaydayStructure Structure = structure;

    /// <exception cref="InvalidOperationException">The planner is not idle.</exception>
    public void SetPosture(Timed<MaydayStructurePosture> postureTimed)
    {
        EnsurePlannerIsIdle();
        Structure.SetPosture(postureTimed);
    }

    /// <exception cref="InvalidOperationException">The planner is not idle.</exception>
    public void SetPosture(Timed<MaydayLegPosture> postureTimed)
    {
        EnsurePlannerIsIdle();
        Structure.SetPostureForAllLegs(postureTimed);
    }

    /// <exception cref="InvalidOperationException">The planner is not idle.</exception>
    public void SetTipPositionsForLegs(Timed<MaydayStructureSet<Xyz>> tipPositionsTimed)
    {
        EnsurePlannerIsIdle();
        Structure.MoveTipsTo(tipPositionsTimed);
    }

    /// <summary>Always throws: this commander does not support moving tips by an offset.</summary>
    /// <exception cref="InvalidOperationException">The planner is not idle.</exception>
    /// <exception cref="NotSupportedException">The planner is idle.</exception>
    public virtual void MoveTipPositions(Timed<MaydayStructureSet<Xyz>> tipDeltasTimed)
    {
        EnsurePlannerIsIdle();
        throw new NotSupportedException(
            "This direct motion commander does not support moving tip positions.");
    }

    /// <summary>Throws unless the planner is idle; every command calls it before it moves the structure.</summary>
    /// <exception cref="InvalidOperationException">The planner is not idle.</exception>
    protected void EnsurePlannerIsIdle()
    {
        if (!planner.Status.IsIdle)
            throw new InvalidOperationException(
                "The motion planner is not idle: it owns the legs until its goal is cleared and its feet are down.");
    }
}
