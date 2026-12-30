using Mayday.Domain.Components;
using RobotDomain.Geometry;
using UnitsNet;

namespace Mayday.Domain.MotionPlanning.Internal.Gait;

/// <summary>
/// How far apart two legs are, seen from above: each leg is the line from its mount to its foot, whatever its posture,
/// because its femur and tibia turn in one upright plane through the mount.
/// </summary>
public static class LegClearance
{
    /// <summary>
    /// The least distance between two legs' lines: a leg's width, an actuator across at most 0.047 m, and the posture
    /// map's error of about 0.01 m.
    /// </summary>
    public static Length Least { get; } = Length.FromMeters(0.06);

    /// <summary>
    /// The distance between the lines of <paramref name="a"/> and <paramref name="b"/>, their feet at these ground
    /// frame points and the thorax at <paramref name="lean"/>; zero when they cross.
    /// </summary>
    public static Length Between(MaydayLegId a, Xyz footA, MaydayLegId b, Xyz footB, Transform lean)
    {
        // Plain metres, kept inside this method: a lift asks for a few hundred pairs.
        var (p, q) = (Flat(MountOf(a, lean)), Flat(footA));
        var (r, s) = (Flat(MountOf(b, lean)), Flat(footB));
        if (Side(p, q, r) * Side(p, q, s) < 0 && Side(r, s, p) * Side(r, s, q) < 0)
            return Length.Zero;

        return Length.FromMeters(Math.Min(
            Math.Min(ToLine(p, r, s), ToLine(q, r, s)),
            Math.Min(ToLine(r, p, q), ToLine(s, p, q))));
    }

    static Xyz MountOf(MaydayLegId legId, Transform lean) => (lean + Thorax.TransformFor(legId)).Xyz;

    static (double X, double Y) Flat(Xyz p) => (p.X.Meters, p.Y.Meters);

    static double Side((double X, double Y) from, (double X, double Y) to, (double X, double Y) p) =>
        (to.X - from.X) * (p.Y - from.Y) - (to.Y - from.Y) * (p.X - from.X);

    static double ToLine((double X, double Y) p, (double X, double Y) from, (double X, double Y) to)
    {
        var (dx, dy) = (to.X - from.X, to.Y - from.Y);
        var squared = dx * dx + dy * dy;
        var t = squared == 0 ? 0 : Math.Clamp(((p.X - from.X) * dx + (p.Y - from.Y) * dy) / squared, 0, 1);
        return double.Hypot(p.X - from.X - t * dx, p.Y - from.Y - t * dy);
    }
}
