using RobotDomain.Geometry;
using RobotDomain.Time;

namespace Mayday.Domain.MotionPlanning;

/// <summary>
/// Commands Mayday's legs directly, by posture or tip position, bypassing motion planning: no goal is planned and no
/// reach budget or joint limit is checked beyond what the structure itself does. Used by behaviors that never walk,
/// such as terminal postures and baby-legs, by <see cref="StandUpSitDown"/> while the belly carries the body, and by
/// tests. Each command sets joint goals that arrive at the
/// given time; the call returns when the goals are set, unless an implementation says it blocks. An implementation
/// may refuse a command with <see cref="InvalidOperationException"/> while the robot's motion planner owns the legs.
/// </summary>
public interface MaydayDirectMotionCommander
{
    /// <summary>Sets a posture per leg, reached at the given time.</summary>
    void SetPosture(Timed<MaydayStructurePosture> postureTimed);

    /// <summary>Sets the same posture on all six legs, reached at the given time.</summary>
    void SetPosture(Timed<MaydayLegPosture> postureTimed);

    /// <summary>
    /// Moves each leg's tip to its position, in the thorax frame, reached at the given time.
    /// </summary>
    void SetTipPositionsForLegs(Timed<MaydayStructureSet<Xyz>> tipPositionsTimed);

    /// <summary>
    /// Moves each leg's tip by its offset from where it is now, reached at the given time.
    /// </summary>
    /// <exception cref="NotSupportedException">The implementation does not support moving tips by an offset.</exception>
    void MoveTipPositions(Timed<MaydayStructureSet<Xyz>> tipDeltasTimed);
}
