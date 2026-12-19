using Mayday.Domain;
using RobotDomain.Geometry;
using RobotDomain.Structures;
using RobotDomain.Time;

namespace MaydayTests.Integration.Domain.MotionPlanning.Base;

/// <summary>
/// A <see cref="MaydayStructure"/> that passes every call on to another and records the tip targets sent through
/// <see cref="MoveTipsTo"/>, so a test sees exactly what a planner commanded.
/// </summary>
internal sealed class RecordingMaydayStructure(MaydayStructure structure) : MaydayStructure
{
    readonly List<Timed<MaydayStructureSet<Xyz>>> _sentTips = [];

    /// <summary>Every set of tip targets sent through <see cref="MoveTipsTo"/>, oldest first.</summary>
    internal IReadOnlyList<Timed<MaydayStructureSet<Xyz>>> SentTips => _sentTips;

    public void MoveTipsTo(Timed<MaydayStructureSet<Xyz>> tipPositionsTimed)
    {
        _sentTips.Add(tipPositionsTimed);
        structure.MoveTipsTo(tipPositionsTimed);
    }

    public void SetPosture(Timed<MaydayStructurePosture> postureTimed) => structure.SetPosture(postureTimed);

    public void SetPostureForAllLegs(Timed<MaydayLegPosture> postureTimed) =>
        structure.SetPostureForAllLegs(postureTimed);

    public void SetStance(Timed<Mayday.Domain.MotionPlanning.Motion> motionTimed) => structure.SetStance(motionTimed);

    public void MoveTipsBy(Timed<Xyz> offsetXyzTimed) => structure.MoveTipsBy(offsetXyzTimed);

    public MaydayStructureSet<MaydayLegPosture> GetPostures() => structure.GetPostures();

    public MaydayLegPosture GetPostureOf(MaydayLegId legId) => structure.GetPostureOf(legId);

    public Timed<MaydayStructureSet<MaydayLegPosture>> GetCommandedPostures() => structure.GetCommandedPostures();

    public Timed<MaydayStructureSet<Xyz>> GetCommandedTipPositions() => structure.GetCommandedTipPositions();

    public MaydayStructureSet<Xyz> GetPositionsOf(LinkName linkName) => structure.GetPositionsOf(linkName);

    public Xyz GetPositionOf(LinkName linkName, MaydayLegId legId) => structure.GetPositionOf(linkName, legId);

    public MaydayStructureSet<Q> GetOrientationsOf(LinkName linkName) => structure.GetOrientationsOf(linkName);

    public MaydayStructureSet<Transform> GetTransformsOf(LinkName linkName) => structure.GetTransformsOf(linkName);
}
