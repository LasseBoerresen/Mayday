using LanguageExt;
using RobotDomain.Geometry;

namespace Mayday.Domain;

public interface LegPostureByPositionMapRepo
{
    LegPostureByPositionMap Load();
    
    void Store(LegPostureByPositionMapDictImpl map);
}