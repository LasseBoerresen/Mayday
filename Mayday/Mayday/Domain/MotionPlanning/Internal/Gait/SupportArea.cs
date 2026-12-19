using RobotDomain.Geometry;
using UnitsNet;

namespace Mayday.Domain.MotionPlanning.Internal.Gait;

/// <summary>
/// The area the grounded feet hold the robot up over, seen from above: the convex hull of their ground positions in
/// the xy plane; their heights are ignored. Immutable.
/// </summary>
public sealed class SupportArea
{
    // The hull's corners in metres, counter-clockwise seen from above, without collinear corners: one point, the two
    // ends of a segment, or a polygon. Plain doubles, kept inside this type: the stability check builds a hull at
    // every sample of every candidate swing, every tick.
    readonly (double X, double Y)[] _hull;

    SupportArea((double X, double Y)[] hull) => _hull = hull;

    /// <summary>The support area of feet standing at <paramref name="groundedFeet"/>.</summary>
    public static SupportArea Of(IEnumerable<Xyz> groundedFeet)
    {
        // Andrew's monotone chain: the lower hull left to right, then the upper hull right to left.
        var points = groundedFeet
            .Select(p => (X: p.X.Meters, Y: p.Y.Meters))
            .Distinct()
            .OrderBy(p => p.X)
            .ThenBy(p => p.Y)
            .ToList();
        if (points.Count < 3)
            return new SupportArea([.. points]);

        // Each chain ends where the other starts, so both drop their last corner.
        return new SupportArea([.. Chain(points).SkipLast(1), .. Chain(Enumerable.Reverse(points)).SkipLast(1)]);
    }

    // The corners that turn left, in order, dropping those that turn right or go straight on.
    static List<(double X, double Y)> Chain(IEnumerable<(double X, double Y)> points)
    {
        var chain = new List<(double X, double Y)>();
        foreach (var p in points)
        {
            while (chain.Count >= 2 && Cross(chain[^2], chain[^1], p) <= 0)
                chain.RemoveAt(chain.Count - 1);
            chain.Add(p);
        }

        return chain;
    }

    /// <summary>
    /// How far <paramref name="point"/>, seen from above, lies inside the edge of the area: positive inside, zero on
    /// the edge, negative outside. Feet that span no area (fewer than three, or all in a line) put every point
    /// outside, at minus its distance to them; without feet it is negative infinity.
    /// </summary>
    public Length SignedDistance(Xyz point)
    {
        if (_hull.Length == 0)
            return Length.FromMeters(double.NegativeInfinity);

        var p = (X: point.X.Meters, Y: point.Y.Meters);
        if (_hull.Length == 1)
            return Length.FromMeters(-Distance(p, _hull[0]));

        var nearest = double.PositiveInfinity;
        var inside = _hull.Length >= 3;
        for (var i = 0; i < _hull.Length; i++)
        {
            var (a, b) = (_hull[i], _hull[(i + 1) % _hull.Length]);
            nearest = Math.Min(nearest, DistanceToSegment(p, a, b));
            inside &= Cross(a, b, p) > 0;
        }

        return Length.FromMeters(inside ? nearest : -nearest);
    }

    // Positive when c lies to the left of the line from a to b.
    static double Cross((double X, double Y) a, (double X, double Y) b, (double X, double Y) c) =>
        (b.X - a.X) * (c.Y - a.Y) - (b.Y - a.Y) * (c.X - a.X);

    static double Distance((double X, double Y) a, (double X, double Y) b) =>
        Math.Sqrt((a.X - b.X) * (a.X - b.X) + (a.Y - b.Y) * (a.Y - b.Y));

    static double DistanceToSegment((double X, double Y) p, (double X, double Y) a, (double X, double Y) b)
    {
        var (dx, dy) = (b.X - a.X, b.Y - a.Y);
        var t = Math.Clamp(((p.X - a.X) * dx + (p.Y - a.Y) * dy) / (dx * dx + dy * dy), 0, 1);
        return Distance(p, (a.X + t * dx, a.Y + t * dy));
    }
}
