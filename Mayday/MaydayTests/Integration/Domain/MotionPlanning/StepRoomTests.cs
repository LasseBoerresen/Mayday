using System.Text;
using JetBrains.Annotations;
using Mayday.Domain;
using Mayday.Domain.Components;
using Mayday.Domain.Internal;
using Mayday.Domain.MotionPlanning;
using RobotDomain.Geometry;
using RobotDomain.Structures;
using UnitsNet;
using Xunit;
using Xunit.Abstractions;
using MaydayTestObjectMother = MaydayTests.Integration.Domain.Base.TestObjectMother;

namespace MaydayTests.Integration.Domain.MotionPlanning;

/// <summary>
/// Measures, and guards, how much room each leg has to step on flat ground at the standing lean, against the robot's
/// default posture map on echo: the ground-plane tip positions the map covers, kept clear of the body by two inward
/// filters, with overlaps between legs split between them.
/// </summary>
[TestSubject(typeof(LegPostureByPositionMap))]
public class StepRoomTests(ITestOutputHelper output)
{
    static readonly LegPostureByPositionMap LeftLegMap = MaydayTestObjectMother.DefaultLegPostureByPositionMap;

    // Right legs look up the left-leg map mirrored in Y, as MaydayLegFactory gives it to them (ADR 0013).
    static readonly LegPostureByPositionMap RightLegMap = new MirroredInYLegPostureByPositionMap(LeftLegMap);

    // Inward filters until postures are kept clear of the body (MAY-76). A femur folded down past -0.25 rev can hit
    // the body (knowledge/root-causes/rear-femur-hits-body.md). Without the outward filter, every leg's coverage
    // reaches far under the body.
    static readonly Angle LowestSafeFemurAngle = Angle.FromRevolutions(-0.25);
    static readonly Length LeastDistanceBeyondMount = Length.FromCentimeters(6);

    // A 6 cm step in any direction needs a disc of half that, plus one map cell (1/64 m) of margin.
    static readonly Length LeastStepRoomRadius = Length.FromCentimeters(3) + Length.FromMeters(1.0 / 64.0);

    static readonly Grid TheGrid = new(Length.FromMillimeters(5), Length.FromMeters(0.45));

    static readonly Dictionary<MaydayLegId, char> Letters = new()
    {
        [MaydayLegId.LeftFront] = 'a', [MaydayLegId.LeftCenter] = 'b', [MaydayLegId.LeftBack] = 'c',
        [MaydayLegId.RightBack] = 'd', [MaydayLegId.RightCenter] = 'e', [MaydayLegId.RightFront] = 'f',
    };

    /// <summary>A square grid of ground-plane points in the thorax frame, centred on the thorax origin.</summary>
    record Grid(Length Step, Length HalfWidth)
    {
        public int Size => (int)Math.Round(2 * HalfWidth / Step) + 1;
        public Length X(int i) => -HalfWidth + i * Step;
        public Length Y(int j) => -HalfWidth + j * Step;

        public (int i, int j) IndexOf(Length x, Length y) =>
            ((int)Math.Round((x + HalfWidth) / Step), (int)Math.Round((y + HalfWidth) / Step));

        public bool Contains(int i, int j) => i >= 0 && j >= 0 && i < Size && j < Size;

        public IEnumerable<(int i, int j)> Points() =>
            from i in Enumerable.Range(0, Size) from j in Enumerable.Range(0, Size) select (i, j);

        public Length Distance(int i, int j, Length x, Length y) =>
            Length.FromMeters(Math.Sqrt(Math.Pow((X(i) - x).Meters, 2) + Math.Pow((Y(j) - y).Meters, 2)));
    }

    record Disc(Length X, Length Y, Length Radius);

    [Fact]
    public void GivenDefaultMap_WhenStandingStill_ThenEveryLegsShareHoldsA6CmStep()
    {
        // Given
        var groundBelowThorax = Motion.StandingStill.Lean.Xyz.Z;

        // When
        var coverage = MaydayLegId.AllLegIds.ToDictionary(l => l, l => CoverageOf(l, groundBelowThorax));
        var shares = MaydayLegId.AllLegIds.ToDictionary(l => l, l => ShareOf(l, coverage));
        var discs = shares.ToDictionary(s => s.Key, s => LargestInscribedDisc(s.Value));

        // Then
        WriteMeasurements(groundBelowThorax, coverage, shares, discs);
        var cramped = discs.Where(d => d.Value.Radius < LeastStepRoomRadius).ToList();
        Assert.True(
            cramped.Count == 0,
            $"Step room below {LeastStepRoomRadius.Centimeters:F2} cm: "
            + string.Join(", ", cramped.Select(d => $"{d.Key} {d.Value.Radius.Centimeters:F2} cm")));
    }

    static LegPostureByPositionMap MapFor(MaydayLegId legId) => legId.Side == Side.Left ? LeftLegMap : RightLegMap;

    static bool IsCovered(MaydayLegId legId, Length x, Length y, Length groundBelowThorax)
    {
        var mount = Thorax.TransformFor(legId);
        var outward = mount.Q.Rotate(new Xyz(1, 0, 0));
        var beyondMount = (x - mount.Xyz.X) * outward.X.Meters + (y - mount.Xyz.Y) * outward.Y.Meters;
        if (beyondMount < LeastDistanceBeyondMount)
            return false;

        var map = MapFor(legId);
        var tipInLegFrame = new Xyz(x, y, -groundBelowThorax).ViewedFrom(legId);

        return map.Covers(tipInLegFrame)
               && map.GetFor(tipInLegFrame, MaydayLegPosture.Standing).FemurAngle >= LowestSafeFemurAngle;
    }

    static bool[,] CoverageOf(MaydayLegId legId, Length groundBelowThorax)
    {
        var covered = new bool[TheGrid.Size, TheGrid.Size];
        foreach (var (i, j) in TheGrid.Points())
            covered[i, j] = IsCovered(legId, TheGrid.X(i), TheGrid.Y(j), groundBelowThorax);
        return covered;
    }

    // A leg's covered points that no other leg covers with a nearer mount: overlaps split along the bisector between
    // the mounts.
    static bool[,] ShareOf(MaydayLegId legId, Dictionary<MaydayLegId, bool[,]> coverage)
    {
        Length MountDistance(MaydayLegId l, int i, int j) =>
            TheGrid.Distance(i, j, Thorax.TransformFor(l).Xyz.X, Thorax.TransformFor(l).Xyz.Y);

        var share = new bool[TheGrid.Size, TheGrid.Size];
        foreach (var (i, j) in TheGrid.Points().Where(p => coverage[legId][p.i, p.j]))
            share[i, j] = !MaydayLegId.AllLegIds.Any(other =>
                other != legId && coverage[other][i, j] && MountDistance(other, i, j) < MountDistance(legId, i, j));

        return share;
    }

    static bool TouchesCovered(bool[,] covered, int i, int j) =>
        new[] { (i - 1, j), (i + 1, j), (i, j - 1), (i, j + 1) }
            .Any(n => TheGrid.Contains(n.Item1, n.Item2) && covered[n.Item1, n.Item2]);

    // The largest disc inside the covered points, by each covered point's distance to the nearest uncovered point
    // beside the covered set, so holes in the map count against it.
    static Disc LargestInscribedDisc(bool[,] covered)
    {
        var edge = TheGrid.Points().Where(p => !covered[p.i, p.j] && TouchesCovered(covered, p.i, p.j)).ToList();
        var inside = TheGrid.Points().Where(p => covered[p.i, p.j]).ToList();
        if (inside.Count == 0 || edge.Count == 0)
            return new Disc(Length.Zero, Length.Zero, Length.Zero);

        return inside
            .Select(p => new Disc(TheGrid.X(p.i), TheGrid.Y(p.j), Length.Zero))
            .Select(d => d with { Radius = edge.Min(e => TheGrid.Distance(e.i, e.j, d.X, d.Y)) })
            .MaxBy(d => d.Radius)!;
    }

    void WriteMeasurements(
        Length groundBelowThorax,
        Dictionary<MaydayLegId, bool[,]> coverage,
        Dictionary<MaydayLegId, bool[,]> shares,
        Dictionary<MaydayLegId, Disc> discs)
    {
        double AreaCm2(bool[,] points) => TheGrid.Points().Count(p => points[p.i, p.j]) * Math.Pow(TheGrid.Step.Centimeters, 2);

        output.WriteLine(
            $"Ground {groundBelowThorax.Centimeters:F1} cm below the thorax, grid {TheGrid.Step.Millimeters} mm, "
            + $"femur >= {LowestSafeFemurAngle.Revolutions} rev, tip >= {LeastDistanceBeyondMount.Centimeters} cm beyond mount.");
        foreach (var legId in MaydayLegId.AllLegIds)
        {
            var disc = discs[legId];
            var footprint = Stance.GetFootprintInGroundFrameFor(legId, Motion.StandingStill.StanceRadius);
            output.WriteLine(
                $"{Letters[legId]} {legId}: coverage {AreaCm2(coverage[legId]):F0} cm2, share {AreaCm2(shares[legId]):F0} cm2, "
                + $"largest disc at ({disc.X.Centimeters:F1}, {disc.Y.Centimeters:F1}) cm, radius {disc.Radius.Centimeters:F1} cm; "
                + $"today's footprint at ({footprint.X.Centimeters:F1}, {footprint.Y.Centimeters:F1}) cm");
        }

        WriteMap(coverage);
    }

    // The coverage at 1 cm per character, forward up and left to the left: a-f legs, * shared, + today's
    // footprints, o mounts. Rows with nothing covered are left out.
    void WriteMap(Dictionary<MaydayLegId, bool[,]> coverage)
    {
        output.WriteLine("Coverage: a LF, b LC, c LB, d RB, e RC, f RF, * shared, + today's footprint, o mount");
        var footprints = MaydayLegId.AllLegIds
            .Select(l => Stance.GetFootprintInGroundFrameFor(l, Motion.StandingStill.StanceRadius))
            .Select(f => TheGrid.IndexOf(f.X, f.Y)).ToList();
        var mounts = MaydayLegId.AllLegIds
            .Select(l => Thorax.TransformFor(l).Xyz)
            .Select(m => TheGrid.IndexOf(m.X, m.Y)).ToList();

        for (var i = TheGrid.Size - 1; i >= 0; i -= 2)
        {
            var line = new StringBuilder();
            for (var j = TheGrid.Size - 1; j >= 0; j -= 2)
                line.Append(CharAt(i, j, coverage, footprints, mounts));
            if (line.ToString().Trim('.').Length > 0)
                output.WriteLine(line.ToString());
        }
    }

    static char CharAt(
        int i, int j, Dictionary<MaydayLegId, bool[,]> coverage, List<(int i, int j)> footprints, List<(int i, int j)> mounts)
    {
        static bool Near(List<(int i, int j)> points, int i, int j) =>
            points.Any(p => Math.Abs(p.i - i) <= 1 && Math.Abs(p.j - j) <= 1);

        if (Near(footprints, i, j))
            return '+';
        if (Near(mounts, i, j))
            return 'o';

        var legs = MaydayLegId.AllLegIds.Where(l => coverage[l][i, j]).ToList();
        return legs.Count switch { 0 => '.', 1 => Letters[legs[0]], _ => '*' };
    }
}
