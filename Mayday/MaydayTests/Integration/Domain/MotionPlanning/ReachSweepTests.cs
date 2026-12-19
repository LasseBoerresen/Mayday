using System.Numerics;
using JetBrains.Annotations;
using Mayday.Domain;
using Mayday.Domain.MotionPlanning;
using Mayday.Domain.MotionPlanning.Internal.Gait;
using MaydayTests.Integration.Domain.MotionPlanning.Base;
using RobotDomain.Geometry;
using UnitsNet;
using Xunit;
using Xunit.Abstractions;

namespace MaydayTests.Integration.Domain.MotionPlanning;

/// <summary>
/// Measures, and guards, <see cref="ReachBudget.Measured"/> against the robot's default posture map on echo:
/// every lean within the budget must leave every leg's tip in its hard region of <see cref="LegRegions"/>.
/// </summary>
[TestSubject(typeof(ReachBudget))]
public class ReachSweepTests(ITestOutputHelper output)
{
    // The margin kept below the measured extremes: 1/64 m, above the map's lookup error of about 1 cm.
    static readonly Length ShiftMargin = Length.FromMeters(1.0 / 64.0);

    // The rotation that moves the tip farthest from the thorax origin, at the standing-still stance, by the shift margin.
    static readonly Angle RotationMargin = Angle.FromRadians(
        ShiftMargin.Meters / MaydayLegId.AllLegIds
            .Select(l => Stance.GetTipPositionInThoraxFrameFor(l, Motion.StandingStill).Length.Meters)
            .Max());

    static readonly Angle RotationResolution = Angle.FromRevolutions(0.0003);
    static readonly Length ShiftResolution = Length.FromMillimeters(0.5);

    // Upper bounds of the searches, well beyond anything the legs reach.
    static readonly Angle RotationSearchLimit = Angle.FromRevolutions(0.25);
    static readonly Length ShiftSearchLimit = Length.FromMeters(0.2);

    /// <summary>
    /// The 26 directions from the centre of a 3×3×3 grid to its other cells: the axes, the 12 edge diagonals,
    /// which include the leg-mount directions and axes mixing in yaw, and the 8 corner diagonals. Used both as
    /// rotation axes and as shift directions; a negative direction stands for the negative angle or shift.
    /// </summary>
    static IReadOnlyList<Vector3> Directions { get; } =
    [
        .. from x in new[] { -1, 0, 1 }
           from y in new[] { -1, 0, 1 }
           from z in new[] { -1, 0, 1 }
           where (x, y, z) != (0, 0, 0)
           select Vector3.Normalize(new Vector3(x, y, z)),
    ];

    static Xyz ToXyz(Vector3 direction, Length distance) =>
        new(distance * direction.X, distance * direction.Y, distance * direction.Z);

    static bool AllLegsInHardRegion(Q rotation, Xyz shift) =>
        ReachSweep.LegsOutsideHardRegion(ReachSweep.StandingStillLeaned(rotation, shift)).Count == 0;

    [Fact]
    public void GivenDefaultMap_WhenStandingStill_ThenEveryLegIsInItsHardRegion()
    {
        // When
        var outside = ReachSweep.LegsOutsideHardRegion(Motion.StandingStill);

        // Then
        Assert.Empty(outside);
    }

    [Fact]
    public void GivenDefaultMap_WhenSearchingTheLargestRotationAndShiftAlone_ThenMeasuredBudgetKeepsAMarginBelowThem()
    {
        // Given
        var measured = ReachBudget.Measured;

        // When
        // A scan outward along each direction, stopping at the first step outside a hard region. Not a binary search:
        // a hard region need not be convex, so a ray can leave it and enter it again, and bisection could step over
        // the gap.
        var largestRotations = Directions
            .Select(axis => (axis, angle: LargestInside(
                RotationSearchLimit.Revolutions, RotationResolution.Revolutions,
                revolutions => AllLegsInHardRegion(Q.FromAxisAngle(axis, Angle.FromRevolutions(revolutions)), Xyz.Zero))))
            .ToList();
        var largestShifts = Directions
            .Select(direction => (direction, meters: LargestInside(
                ShiftSearchLimit.Meters, ShiftResolution.Meters,
                meters => AllLegsInHardRegion(Q.Unit, ToXyz(direction, Length.FromMeters(meters))))))
            .ToList();

        var (weakestAxis, smallestRotation) = largestRotations.MinBy(r => r.angle);
        var (weakestDirection, smallestShift) = largestShifts.MinBy(s => s.meters);

        // Then
        output.WriteLine($"Largest rotation alone: smallest {smallestRotation:F4} rev, about axis {weakestAxis}.");
        output.WriteLine($"Largest shift alone: smallest {smallestShift * 100:F2} cm, in direction {weakestDirection}.");
        output.WriteLine($"Rotation margin {RotationMargin.Revolutions:F4} rev, shift margin {ShiftMargin.Centimeters:F2} cm.");
        foreach (var (axis, angle) in largestRotations)
            output.WriteLine($"  rotation about {axis}: {angle:F4} rev");
        foreach (var (direction, meters) in largestShifts)
            output.WriteLine($"  shift in {direction}: {meters * 100:F2} cm");

        Assert.True(
            measured.MaxRotation.Revolutions <= smallestRotation - RotationMargin.Revolutions + 1e-9,
            $"R0 {measured.MaxRotation.Revolutions:F4} rev must be at most {smallestRotation - RotationMargin.Revolutions:F4} rev");
        Assert.True(
            measured.MaxShift.Meters <= smallestShift - ShiftMargin.Meters + 1e-9,
            $"T0 {measured.MaxShift.Centimeters:F2} cm must be at most {(smallestShift - ShiftMargin.Meters) * 100:F2} cm");
    }

    [Fact]
    public void GivenMeasuredBudget_WhenLeaningAnywhereWithinIt_ThenEveryLegIsInItsHardRegion()
    {
        // Given
        var budget = ReachBudget.Measured;

        // Fixed points on the budget's edge: every rotation axis with every shift direction, at five splits.
        double[] rotationShares = [0, 0.25, 0.5, 0.75, 1];
        var edgePoints =
            from axis in Directions
            from direction in Directions
            from share in rotationShares
            select (axis, direction, rotationShare: share, shiftShare: 1 - share);

        // Seeded random points over the whole budget, on and inside its edge.
        var random = new Random(111);
        var randomPoints = Enumerable.Range(0, 500).Select(_ =>
        {
            var share = random.NextDouble();
            var used = 1 - random.NextDouble(); // (0, 1]
            return (axis: RandomDirection(random), direction: RandomDirection(random),
                rotationShare: used * share, shiftShare: used * (1 - share));
        });

        // When
        var failures = new List<string>();
        var lowestMount = Length.FromMeters(double.MaxValue);
        foreach (var (axis, direction, rotationShare, shiftShare) in edgePoints.Concat(randomPoints))
        {
            var rotation = Q.FromAxisAngle(axis, budget.MaxRotation * rotationShare);
            var shift = ToXyz(direction, budget.MaxShift * shiftShare);
            var motion = ReachSweep.StandingStillLeaned(rotation, shift);

            var outside = ReachSweep.LegsOutsideHardRegion(motion);
            if (outside.Count > 0)
                failures.Add(
                    $"{string.Join(", ", outside)} outside the hard region at rotation {(budget.MaxRotation * rotationShare).Revolutions:F4} rev "
                    + $"about {axis}, shift {(budget.MaxShift * shiftShare).Centimeters:F2} cm in {direction}");

            lowestMount = Length.FromMeters(Math.Min(lowestMount.Meters, ReachSweep.LowestMountHeight(motion).Meters));
        }

        // Then
        output.WriteLine($"Lowest leg mount within the budget: {lowestMount.Centimeters:F2} cm above the ground.");
        Assert.True(failures.Count == 0, $"{failures.Count} leans leave a hard region, first ones:\n{string.Join("\n", failures.Take(10))}");
    }

    // The last value, stepping from 0 by the resolution up to the limit, before the first one for which isInside
    // fails; the limit if none fails.
    static double LargestInside(double limit, double resolution, Func<double, bool> isInside)
    {
        var covered = 0.0;
        for (var value = resolution; value <= limit; value += resolution)
        {
            if (!isInside(value))
                return covered;
            covered = value;
        }

        return covered;
    }

    // Uniform on the unit sphere, by rejection from the cube.
    static Vector3 RandomDirection(Random random)
    {
        while (true)
        {
            var v = new Vector3(
                (float)(random.NextDouble() * 2 - 1), (float)(random.NextDouble() * 2 - 1), (float)(random.NextDouble() * 2 - 1));
            var length = v.Length();
            if (length is > 1e-3f and <= 1f)
                return v / length;
        }
    }
}
