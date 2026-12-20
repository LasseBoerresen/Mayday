using Mayday.Domain;
using RobotDomain.Geometry;
using RobotDomain.Structures;
using RobotDomain.Time;

namespace MaydayTests.Integration.Domain.MotionPlanning.Base;

/// <summary>
/// A <see cref="MaydayStructure"/> that passes every call on to another and records the tip targets sent through
/// <see cref="MoveTipsTo"/>, and where the tips are right after each, so a test sees exactly what a planner or
/// commander commanded and, on echo joints, where the looked-up postures put the tips. Safe to call from several
/// threads.
/// </summary>
internal sealed class RecordingMaydayStructure(MaydayStructure structure) : MaydayStructure
{
    readonly Lock _lock = new();
    readonly List<Timed<MaydayStructureSet<Xyz>>> _sentTips = [];
    readonly List<MaydayStructureSet<Xyz>> _reachedTips = [];

    /// <summary>Every set of tip targets sent through <see cref="MoveTipsTo"/>, oldest first.</summary>
    internal IReadOnlyList<Timed<MaydayStructureSet<Xyz>>> SentTips
    {
        get
        {
            lock (_lock)
                return [.. _sentTips];
        }
    }

    /// <summary>
    /// Where the tips were, in the thorax frame, right after each <see cref="MoveTipsTo"/>, in the order of
    /// <see cref="SentTips"/>.
    /// </summary>
    internal IReadOnlyList<MaydayStructureSet<Xyz>> ReachedTips
    {
        get
        {
            lock (_lock)
                return [.. _reachedTips];
        }
    }

    public void MoveTipsTo(Timed<MaydayStructureSet<Xyz>> tipPositionsTimed)
    {
        lock (_lock)
        {
            _sentTips.Add(tipPositionsTimed);
            structure.MoveTipsTo(tipPositionsTimed);
            _reachedTips.Add(structure.GetPositionsOf(LinkName.Tip));
        }
    }

    public void SetPosture(Timed<MaydayStructurePosture> postureTimed) => structure.SetPosture(postureTimed);

    public void SetPostureForAllLegs(Timed<MaydayLegPosture> postureTimed) =>
        structure.SetPostureForAllLegs(postureTimed);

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
