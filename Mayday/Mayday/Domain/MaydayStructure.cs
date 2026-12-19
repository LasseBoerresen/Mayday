using RobotDomain.Geometry;
using RobotDomain.Structures;
using RobotDomain.Time;

namespace Mayday.Domain;

public interface MaydayStructure : MaydayStructureView
{
    void SetPosture(Timed<MaydayStructurePosture> postureTimed);

    void SetPostureForAllLegs(Timed<MaydayLegPosture> postureTimed);

    void MoveTipsBy(Timed<Xyz> offsetXyzTimed);

    void MoveTipsTo(Timed<MaydayStructureSet<Xyz>> tipPositionsTimed);
}
