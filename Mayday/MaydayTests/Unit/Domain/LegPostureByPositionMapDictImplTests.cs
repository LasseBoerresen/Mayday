using AwesomeAssertions;
using JetBrains.Annotations;
using Mayday.Domain;
using RobotDomain.Geometry;
using TestSupport;
using UnitsNet;
using Xunit;

namespace MaydayTests.Unit.Domain;

[TestSubject(typeof(LegPostureByPositionMapDictImpl))]
public class LegPostureByPositionMapDictImplTests
{
    [Fact]
    public void GivenNeutralMap_WhenGetForOrigin_ThenReturnsNeutralPosture()
    {
        // Given
        var map = LegPostureByPositionMapDictImpl.CreateNeutral();

        // When
        var posture = map.GetFor(Xyz.Zero, MaydayLegPosture.NeutralWithStraightFemur);

        // Then
        posture.Should().Be(MaydayLegPosture.Neutral);
    }

    [Fact]
    public void GivenTwoMapsOfTheSameDictionary_WhenCompared_ThenAreEqual()
    {
        // Given
        Dictionary<Xyz, List<MaydayLegPosture>> postures = new() { [Xyz.Zero] = [MaydayLegPosture.Neutral] };
        var map = new LegPostureByPositionMapDictImpl(postures);

        // When
        var same = new LegPostureByPositionMapDictImpl(postures);

        // Then
        Assert.Equal(map, same);
        Assert.Equal(map.GetHashCode(), same.GetHashCode());
        Assert.NotEqual(map, LegPostureByPositionMapDictImpl.CreateNeutral());
    }

    [Fact]
    public void GivenNeutralMap_WhenGetForUnmappedPosition_ThenFallsBackToCurrentPosture()
    {
        // Given
        var map = LegPostureByPositionMapDictImpl.CreateNeutral();
        var currentPosture = MaydayLegPosture.FromRevolutions(0.1, 0.2, 0.3);

        // When
        var posture = map.GetFor(new Xyz(1, 1, 1), currentPosture);

        // Then
        posture.Should().Be(currentPosture);
    }

    // The map's cell size: cells are centred on its multiples.
    static readonly double Cell = LegPostureByPositionMapDictImpl.CellSize.Meters;

    // 0.3 cells along +x from the origin cell's centre: its cell is the origin and the cell it blends with is +x.
    static readonly Xyz TipBetweenOriginAndPlusXCell = new(0.3 * Cell, 0, 0);

    public record CoversInput(TestId Id, Xyz[] MappedCells, Xyz TipPosition, bool CoveredExpected)
    {
        public override string ToString() => Id;
    }

    public static TheoryData<CoversInput> DataFor_GivenMappedCells_WhenCovers_ThenTrueOnlyWhenCellAndBlendNeighbourAreMapped() =>
        new()
        {
            new(
                Id: "cell and blend neighbour mapped",
                MappedCells: [Xyz.Zero, new Xyz(Cell, 0, 0)],
                TipPosition: TipBetweenOriginAndPlusXCell,
                CoveredExpected: true),
            new(
                Id: "cell missing",
                MappedCells: [new Xyz(Cell, 0, 0)],
                TipPosition: TipBetweenOriginAndPlusXCell,
                CoveredExpected: false),
            new(
                Id: "blend neighbour missing",
                MappedCells: [Xyz.Zero],
                TipPosition: TipBetweenOriginAndPlusXCell,
                CoveredExpected: false),
            new(
                Id: "only the neighbour on the other side mapped",
                MappedCells: [Xyz.Zero, new Xyz(-Cell, 0, 0)],
                TipPosition: TipBetweenOriginAndPlusXCell,
                CoveredExpected: false),
            new(
                Id: "on the cell's centre, no neighbour mapped",
                MappedCells: [Xyz.Zero],
                TipPosition: Xyz.Zero,
                CoveredExpected: true),
            new(
                Id: "on the centre of an unmapped cell",
                MappedCells: [new Xyz(-Cell, -Cell, -Cell), new Xyz(Cell, 0, 0)],
                TipPosition: Xyz.Zero,
                CoveredExpected: false),
        };

    [Theory]
    [MemberData(nameof(DataFor_GivenMappedCells_WhenCovers_ThenTrueOnlyWhenCellAndBlendNeighbourAreMapped))]
    public void GivenMappedCells_WhenCovers_ThenTrueOnlyWhenCellAndBlendNeighbourAreMapped(CoversInput input)
    {
        // Given
        var map = new LegPostureByPositionMapDictImpl(
            input.MappedCells.ToDictionary(cell => cell, _ => new List<MaydayLegPosture> { MaydayLegPosture.Neutral }));

        // When
        var covered = map.Covers(input.TipPosition);

        // Then
        covered.Should().Be(input.CoveredExpected, input.Id);
    }

    // Coarse steps keep these builds fast; the robot's map is built the same way at 1/384 rev.
    static readonly Angle CoarseStep = Angle.FromRevolutions(1.0 / 16);

    [Fact]
    public void GivenCoarseStep_WhenBuildNew_ThenNoCellHoldsTwoPosturesThatReachItTheSameWay()
    {
        // When
        var map = LegPostureByPositionMapDictImpl.BuildNew(CoarseStep);

        // Then
        var sameWay = map.Map
            .SelectMany(cell => cell.Value.SelectMany((a, i) => cell.Value.Skip(i + 1).Select(b => (a, b))))
            .Where(pair => MaxJointDifference(pair.a, pair.b) < Angle.FromRevolutions(0.05))
            .ToList();
        map.Map.Should().NotBeEmpty();
        sameWay.Should().BeEmpty("each way of reaching a cell keeps one posture");
    }

    [Fact]
    public void GivenHalfTheStep_WhenBuildNew_ThenKeepsEveryCellOfTheCoarserMapAndFillsMore()
    {
        // When
        var coarse = LegPostureByPositionMapDictImpl.BuildNew(CoarseStep);
        var fine = LegPostureByPositionMapDictImpl.BuildNew(CoarseStep / 2);

        // Then
        coarse.Map.Keys.Should().BeSubsetOf(fine.Map.Keys);
        fine.Map.Count.Should().BeGreaterThan(coarse.Map.Count);
    }

    static Angle MaxJointDifference(MaydayLegPosture a, MaydayLegPosture b) =>
        new[] { a.CoxaAngle - b.CoxaAngle, a.FemurAngle - b.FemurAngle, a.TibiaAngle - b.TibiaAngle }
            .Select(d => d < Angle.Zero ? -d : d)
            .Max();

    [Fact]
    public void GivenEchoLegFactory_WhenCreateEchoStructure_ThenSucceeds()
    {
        // When
        var create = () => MaydayStructureFactory.CreateEcho();

        // Then
        create.Should().NotThrow();
    }
}
