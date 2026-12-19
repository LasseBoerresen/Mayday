using JetBrains.Annotations;
using Mayday.Domain;
using Mayday.Domain.Components;
using Mayday.Domain.MotionPlanning;
using RobotDomain.Geometry;
using RobotDomain.Time;
using UnitsNet;
using Xunit;
using Xunit.Abstractions;
using MaydayTestObjectMother = MaydayTests.Integration.Domain.Base.TestObjectMother;

namespace MaydayTests.Integration.Domain;

/// <summary>
/// Guards the posture map the robot uses against holes, cells it misses inside its reach, and against tip moves that
/// miss their target where the feet walk.
/// </summary>
[TestSubject(typeof(LegPostureByPositionMapDictImpl))]
public class DefaultLegPostureByPositionMapTests(ITestOutputHelper output)
{
    static readonly double CellMeters = LegPostureByPositionMapDictImpl.CellSize.Meters;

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

    [Fact]
    public void GivenEachLegsFootprint_WhenMovingItsTipWithin3CmOfIt_ThenTheTipLandsWithin4MmOfTheTarget()
    {
        // Given: a cube of targets 3 cm to each side of each leg's footprint at the standing lean, 3 mm apart.
        var map = MaydayTestObjectMother.DefaultLegPostureByPositionMap;
        var offsets = Enumerable.Range(-10, 21).Select(i => Length.FromMillimeters(3 * i)).ToList();

        // When
        var errors = MaydayLegId.AllLegIds.SelectMany(legId =>
        {
            var leg = MaydayTestObjectMother.CreateEchoLegWithDefaultMap(legId);
            var footprint = (Transform.FromXyz(Stance.GetFootprintInGroundFrameFor(legId, Stance.DefaultStanceRadius))
                - Motion.StandingStill.Lean).Xyz.ViewedFrom(legId);
            // Right legs look the left-leg map up mirrored in Y, as the planner does.
            var start = MirroredInYLegPostureByPositionMap.ForLeg(legId, map).GetFor(footprint, MaydayLegPosture.Standing);
            return
                from x in offsets
                from y in offsets
                from z in offsets
                let target = footprint + new Xyz(x, y, z)
                select (legId, target, Error: TipError(leg, start, target));
        }).ToList();

        // Then
        var worst = errors.MaxBy(e => e.Error);
        output.WriteLine($"{errors.Count} targets; worst {worst.Error.Millimeters:F2} mm, {worst.legId} at {worst.target}.");
        Assert.True(
            worst.Error <= Length.FromMillimeters(4),
            $"{worst.legId}'s tip landed {worst.Error.Millimeters:F2} mm from {worst.target}.");
    }

    // How far the leg's tip lands from the target when moved there from the starting posture.
    static Length TipError(MaydayLeg leg, MaydayLegPosture start, Xyz target)
    {
        leg.SetPosture(Timed<MaydayLegPosture>.Passed(start));
        leg.MoveTipPositionTo(Timed<Xyz>.Passed(target));
        return (leg.GetTipPosition() - target).Length;
    }

    static (int I, int J, int K) CellOf(Xyz position) =>
        ((int)Math.Round(position.X.Meters / CellMeters), (int)Math.Round(position.Y.Meters / CellMeters),
            (int)Math.Round(position.Z.Meters / CellMeters));

    static (int I, int J, int K) Moved((int I, int J, int K) c, (int I, int J, int K) f) =>
        (c.I + f.I, c.J + f.J, c.K + f.K);
}
