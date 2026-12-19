using Mayday.Domain.MotionPlanning;
using RobotDomain.Geometry;
using RobotDomain.Structures;
using RobotDomain.Time;

namespace Mayday.Domain;

public interface MaydayStructure : MaydayStructureView
{
    void SetPosture(Timed<MaydayStructurePosture> postureTimed);

    void SetPostureForAllLegs(Timed<MaydayLegPosture> postureTimed);

    /// <summary>
    /// Absolutely place all tips at their nominal footprints on flat ground, so
    /// the thorax ends up leaning as the motion describes. Excludes the twist. 
    /// </summary>
    void SetStance(Timed<Motion> motionTimed);

    void MoveTipsBy(Timed<Xyz> offsetXyzTimed);

    void MoveTipsTo(Timed<MaydayStructureSet<Xyz>> tipPositionsTimed);
}
