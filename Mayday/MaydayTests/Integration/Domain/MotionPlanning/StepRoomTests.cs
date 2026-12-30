using System.Text;
using JetBrains.Annotations;
using Mayday.Domain;
using Mayday.Domain.Components;
using Mayday.Domain.MotionPlanning;
using Mayday.Domain.MotionPlanning.Internal.Gait;
using RobotDomain.Geometry;
using UnitsNet;
using Xunit;
using Xunit.Abstractions;
using MaydayTestObjectMother = MaydayTests.Integration.Domain.Base.TestObjectMother;

namespace MaydayTests.Integration.Domain.MotionPlanning;

/// <summary>
/// Measures, and guards, how much room each leg has to step on flat ground at the standing lean, against the robot's
/// default posture map: the ground-plane points in each leg's coverage of <see cref="LegRegions"/>, which keeps them
/// clear of the body, and splits overlaps between legs, which the walking core lets both legs use.
/// </summary>
[TestSubject(typeof(LegRegions))]
public class StepRoomTests(ITestOutputHelper output)
{
    static readonly LegRegions Regions = MaydayTestObjectMother.DefaultLegRegions;

    // A 6 cm step in any direction needs a disc of half that, plus 1/64 m of margin for the map's lookup error.
    static readonly Length LeastStepRoomRadius = Length.FromCentimeters(3) + Length.FromMeters(1.0 / 64.0);

    // A step of at least the minimum, from half a step before the footprint to half a step after it, kept the
    // soft-region margin inside the hard region, which lies one region cell inside the coverage.
    static readonly Length LeastRoomAtFootprint =
        WalkingParameters.Default.MinimumStep / 2 + WalkingParameters.Default.SoftRegionMargin + LegRegions.CellSize;

    // The widths measured and the length between two measured widths, which also lands on the default width.
    static readonly Length NarrowestMeasured = Length.FromMeters(0.19);
    static readonly Length WidestMeasured = Length.FromMeters(0.34);
    static readonly Length WidthIncrement = Length.FromMeters(0.005);

    // How finely the room at a footprint is measured: rays this many to a revolution, marched in coarse steps, then
    // in fine steps.
    const int RoomHeadings = 360;
    static readonly Length CoarseRoomStep = Length.FromMillimeters(4);
    static readonly Length RoomStep = Length.FromMillimeters(0.5);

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
        var discs = coverage.ToDictionary(s => s.Key, s => LargestInscribedDisc(s.Value));

        // Then
        WriteMeasurements(groundBelowThorax, coverage, discs);
        var cramped = discs.Where(d => d.Value.Radius < LeastStepRoomRadius).ToList();
        Assert.True(
            cramped.Count == 0,
            $"Step room below {LeastStepRoomRadius.Centimeters:F2} cm: "
            + string.Join(", ", cramped.Select(d => $"{d.Key} {d.Value.Radius.Centimeters:F2} cm")));
    }

    [Fact]
    public void GivenDefaultMap_WhenStandingStillAtEveryWidthInTheRange_ThenEveryLegHasRoomForTheMinimumStepAtItsFootprint()
    {
        // Given
        var groundBelowThorax = Motion.StandingStill.Lean.Xyz.Z;
        var range = WalkingParameters.Default.StanceWidthRange;

        // When
        // Keyed by the width in whole micrometres, so a width in the range is measured once with the one it lands on.
        // Each width is measured on its own, so all the cores measure them.
        static long KeyOf(Length width) => (long)Math.Round(width.Micrometers);
        var measuredWidths = WidthsBetween(NarrowestMeasured, WidestMeasured);
        var widthsInRange = WidthsBetween(range.Min, range.Max);
        var rooms = measuredWidths.Concat(widthsInRange)
            .DistinctBy(KeyOf)
            .AsParallel()
            .ToDictionary(KeyOf, w => RoomAtFootprints(w, groundBelowThorax));
        var measured = measuredWidths.Select(w => (Width: w, Room: rooms[KeyOf(w)])).ToList();
        var inRange = widthsInRange.Select(w => (Width: w, Room: rooms[KeyOf(w)])).ToList();

        // Then
        WriteRoomByWidth(measured);
        var cramped = inRange
            .SelectMany(w => w.Room.Where(r => r.Value < LeastRoomAtFootprint).Select(r => (w.Width, Leg: r.Key, r.Value)))
            .ToList();
        Assert.True(
            cramped.Count == 0,
            $"Room at the footprint below {LeastRoomAtFootprint.Centimeters:F2} cm: "
            + string.Join(
                ", ", cramped.Select(c => $"{c.Leg} at {c.Width.Centimeters:F2} cm {c.Value.Centimeters:F2} cm")));
    }

    // The widths from the least to the greatest, an increment apart, the greatest included.
    static List<Length> WidthsBetween(Length least, Length greatest)
    {
        var count = (int)Math.Floor((greatest - least) / WidthIncrement + 1e-9);
        var widths = Enumerable.Range(0, count + 1).Select(k => least + k * WidthIncrement).ToList();
        if (greatest - widths[^1] > Length.FromMicrometers(1))
            widths.Add(greatest);
        return widths;
    }

    // Each leg's room at its footprint for the width: how far its coverage reaches from the footprint along the
    // heading where it reaches least, or zero when the footprint itself is not covered. Rays every 1/360 rev are
    // about 1.6 mm apart at 9 cm, far closer than a region cell of 1/64 m. Each ray is marched in coarse steps, much
    // shorter than a region cell, to its first uncovered point, then in fine steps from the last covered one, so the
    // room is the last covered point, within one fine step below the coverage's edge.
    static Dictionary<MaydayLegId, Length> RoomAtFootprints(Length width, Length groundBelowThorax) =>
        MaydayLegId.AllLegIds.ToDictionary(l => l, l =>
        {
            var footprint = Stance.GetFootprintInGroundFrameFor(l, width);
            var viewedFromLeg = Thorax.XyzViewedAs(l);
            bool Covered(Length dx, Length dy) => Regions.InCoverage(
                l, viewedFromLeg(new Xyz(footprint.X + dx, footprint.Y + dy, -groundBelowThorax)));

            if (!Covered(Length.Zero, Length.Zero))
                return Length.Zero;

            return Enumerable.Range(0, RoomHeadings)
                .Select(h => Angle.FromRevolutions((double)h / RoomHeadings))
                .Min(heading =>
                {
                    var (cos, sin) = (Math.Cos(heading.Radians), Math.Sin(heading.Radians));
                    bool CoveredAt(Length reach) => Covered(reach * cos, reach * sin);

                    var reach = Length.Zero;
                    while (reach < LegRegions.TravelLimit && CoveredAt(reach + CoarseRoomStep))
                        reach += CoarseRoomStep;
                    while (CoveredAt(reach + RoomStep))
                        reach += RoomStep;
                    return reach;
                });
        });

    void WriteRoomByWidth(List<(Length Width, Dictionary<MaydayLegId, Length> Room)> measured)
    {
        output.WriteLine(
            $"Room at each footprint, in cm, at the standing lean; the least allowed is {LeastRoomAtFootprint.Centimeters:F2} cm.");
        output.WriteLine("Width    Share  " + string.Join(" ", MaydayLegId.AllLegIds.Select(l => $"{Letters[l],6}")));
        foreach (var (width, room) in measured)
            output.WriteLine(
                $"{width.Centimeters,5:F2}  {width / Stance.DefaultStanceRadius,5:F2}  "
                + string.Join(" ", MaydayLegId.AllLegIds.Select(l => $"{room[l].Centimeters,6:F2}")));

        // The widest run of measured widths around the default where every leg has room.
        var roomy = measured.Select(m => m.Room.Values.All(r => r >= LeastRoomAtFootprint)).ToList();
        var middle = measured.FindIndex(m => (m.Width - Stance.DefaultStanceRadius).Abs() < Length.FromMicrometers(1));
        if (middle < 0 || !roomy[middle])
        {
            output.WriteLine("No room at the default width.");
            return;
        }

        var (first, last) = (middle, middle);
        while (first > 0 && roomy[first - 1]) first--;
        while (last < measured.Count - 1 && roomy[last + 1]) last++;
        output.WriteLine(
            $"Widest range measured with room: {measured[first].Width.Centimeters:F2} to "
            + $"{measured[last].Width.Centimeters:F2} cm ({measured[first].Width / Stance.DefaultStanceRadius:F2} to "
            + $"{measured[last].Width / Stance.DefaultStanceRadius:F2} times the default).");
    }

    static bool[,] CoverageOf(MaydayLegId legId, Length groundBelowThorax)
    {
        var covered = new bool[TheGrid.Size, TheGrid.Size];
        foreach (var (i, j) in TheGrid.Points())
            covered[i, j] = Regions.InCoverage(
                legId, new Xyz(TheGrid.X(i), TheGrid.Y(j), -groundBelowThorax).ViewedFrom(legId));
        return covered;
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
        Dictionary<MaydayLegId, Disc> discs)
    {
        double AreaCm2(bool[,] points) => TheGrid.Points().Count(p => points[p.i, p.j]) * Math.Pow(TheGrid.Step.Centimeters, 2);

        output.WriteLine(
            $"Ground {groundBelowThorax.Centimeters:F1} cm below the thorax, grid {TheGrid.Step.Millimeters} mm, "
            + "coverage as LegRegions filters it.");
        foreach (var legId in MaydayLegId.AllLegIds)
        {
            var disc = discs[legId];
            var footprint = Stance.GetFootprintInGroundFrameFor(legId, Motion.StandingStill.StanceRadius);
            output.WriteLine(
                $"{Letters[legId]} {legId}: coverage {AreaCm2(coverage[legId]):F0} cm2, "
                + $"largest disc at ({disc.X.Centimeters:F1}, {disc.Y.Centimeters:F1}) cm, radius {disc.Radius.Centimeters:F1} cm; "
                + $"today's footprint at ({footprint.X.Centimeters:F1}, {footprint.Y.Centimeters:F1}) cm");
        }

        WriteMap(coverage);
    }

    // The coverage at 1 cm per character, forward up and left to the left: a-f legs, + today's footprints, o mounts.
    // Rows with nothing covered are left out.
    void WriteMap(Dictionary<MaydayLegId, bool[,]> coverage)
    {
        output.WriteLine("Coverage: a LF, b LC, c LB, d RB, e RC, f RF, + today's footprint, o mount");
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

        return MaydayLegId.AllLegIds.Where(l => coverage[l][i, j]).Select(l => Letters[l]).FirstOrDefault('.');
    }
}
