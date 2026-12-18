using JetBrains.Annotations;
using Mayday.Domain;
using RobotDomain.Geometry;
using Xunit;
using MaydayTestObjectMother = MaydayTests.Integration.Domain.Base.TestObjectMother;

namespace MaydayTests.Integration.Domain;

/// <summary>Guards the posture map the robot uses against holes, cells it misses inside its reach.</summary>
[TestSubject(typeof(LegPostureByPositionMapDictImpl))]
public class DefaultLegPostureByPositionMapTests
{
    static readonly double CellMeters = 1.0 / 64;

    static readonly (int I, int J, int K)[] Faces = [(1, 0, 0), (-1, 0, 0), (0, 1, 0), (0, -1, 0), (0, 0, 1), (0, 0, -1)];

    [Fact]
    public void GivenDefaultMap_WhenLookingForMissingCells_ThenNoneHasAllSixFaceNeighboursInTheMap()
    {
        // Given
        var map = (LegPostureByPositionMapDictImpl)MaydayTestObjectMother.DefaultLegPostureByPositionMap;
        var cells = map.Map.Keys.Select(CellOf).ToHashSet();

        // When
        var holes = cells
            .SelectMany(c => Faces.Select(f => Moved(c, f)))
            .Where(c => !cells.Contains(c) && Faces.All(f => cells.Contains(Moved(c, f))))
            .Distinct()
            .ToList();

        // Then
        Assert.True(holes.Count == 0, $"{holes.Count} holes, first at cell {holes.FirstOrDefault()}.");
    }

    static (int I, int J, int K) CellOf(Xyz position) =>
        ((int)Math.Round(position.X.Meters / CellMeters), (int)Math.Round(position.Y.Meters / CellMeters),
            (int)Math.Round(position.Z.Meters / CellMeters));

    static (int I, int J, int K) Moved((int I, int J, int K) c, (int I, int J, int K) f) =>
        (c.I + f.I, c.J + f.J, c.K + f.K);
}
