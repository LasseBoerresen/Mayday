using Mayday.Domain;
using Mayday.Domain.MotionPlanning;
using RobotDomain.Geometry;
using UnitsNet;

namespace Mayday.DataAccess;

/// <summary>The saved legs' regions: the key they were saved under and, per leg by name, the cells it reaches.</summary>
internal sealed record LegRegionsDao(string Key, Dictionary<string, List<ReachedCellDao>> Legs)
{
    public static LegRegionsDao FromDomain(string key, LegReachSurvey survey) =>
        new(key, survey.Legs.ToDictionary(l => NameOf(l.Key), l => l.Value.Select(ReachedCellDao.FromDomain).ToList()));

    /// <exception cref="FormatException">A leg name names no leg.</exception>
    public LegReachSurvey ToDomain() =>
        new(Legs.ToDictionary(
            l => LegIdOf(l.Key),
            IReadOnlyList<ReachedCell> (l) => l.Value.Select(c => c.ToDomain()).ToList()));

    // "LeftFront", "RightRear" and so on.
    static string NameOf(MaydayLegId legId) => $"{legId.Side}{legId.SidePosition}";

    static MaydayLegId LegIdOf(string name) =>
        MaydayLegId.AllLegIds.FirstOrDefault(l => NameOf(l) == name)
        ?? throw new FormatException($"Not a leg name: {name}");
}

/// <summary>One reached cell: its centre in the leg's frame in meters, and its neighbour bits.</summary>
internal readonly record struct ReachedCellDao(double X, double Y, double Z, int TowardNeighbours)
{
    public static ReachedCellDao FromDomain(ReachedCell cell) =>
        new(cell.Centre.X.Meters, cell.Centre.Y.Meters, cell.Centre.Z.Meters, cell.TowardNeighbours);

    public ReachedCell ToDomain() =>
        new(new Xyz(Length.FromMeters(X), Length.FromMeters(Y), Length.FromMeters(Z)), TowardNeighbours);
}
