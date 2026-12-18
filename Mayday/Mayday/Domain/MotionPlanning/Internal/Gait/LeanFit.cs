using RobotDomain.Geometry;
using UnitsNet;

namespace Mayday.Domain.MotionPlanning.Internal.Gait;

/// <summary>
/// Estimates the lean from where the feet are: the thorax pose over the least-squares ground plane through the
/// tips, assuming every foot stands on flat ground.
/// </summary>
public static class LeanFit
{
    /// <summary>
    /// The lean whose ground plane best fits <paramref name="thoraxFrameTips"/>, at least three tips not on one
    /// line, in the thorax frame: its height above the plane, and the roll and pitch that tilt the plane to them.
    /// Its x, y and yaw are zero, since a plane cannot show them.
    /// </summary>
    public static Transform Of(IEnumerable<Xyz> thoraxFrameTips)
    {
        var (a, b, c) = PlaneThrough(thoraxFrameTips.Select(t => (t.X.Meters, t.Y.Meters, t.Z.Meters)).ToList());

        // The plane z = a x + b y + c has the unit normal n = (-a, -b, 1) / |(-a, -b, 1)| in the thorax frame. For a
        // lean of height h, roll r and pitch p, the ground satisfies n · tip = -h with n = Q⁻¹ ez =
        // (-sin p, sin r cos p, cos r cos p).
        var norm = Math.Sqrt(a * a + b * b + 1);
        var (nx, ny, nz) = (-a / norm, -b / norm, 1 / norm);
        var height = -c / norm;
        var pitch = Math.Asin(-nx);
        var roll = Math.Atan2(ny, nz);

        return new Transform(
            new Xyz(0, 0, height),
            Q.FromRpy(new Rpy(Angle.FromRadians(roll), Angle.FromRadians(pitch), Angle.Zero)));
    }

    // Least squares of z = a x + b y + c: the normal equations, solved by Cramer's rule.
    static (double A, double B, double C) PlaneThrough(IReadOnlyList<(double X, double Y, double Z)> points)
    {
        double sxx = 0, sxy = 0, sx = 0, syy = 0, sy = 0, sxz = 0, syz = 0, sz = 0;
        foreach (var (x, y, z) in points)
        {
            (sxx, sxy, sx, syy, sy) = (sxx + x * x, sxy + x * y, sx + x, syy + y * y, sy + y);
            (sxz, syz, sz) = (sxz + x * z, syz + y * z, sz + z);
        }

        double n = points.Count;
        var det = Det(sxx, sxy, sx, sxy, syy, sy, sx, sy, n);

        return (
            Det(sxz, sxy, sx, syz, syy, sy, sz, sy, n) / det,
            Det(sxx, sxz, sx, sxy, syz, sy, sx, sz, n) / det,
            Det(sxx, sxy, sxz, sxy, syy, syz, sx, sy, sz) / det);
    }

    static double Det(double a, double b, double c, double d, double e, double f, double g, double h, double i) =>
        a * (e * i - f * h) - b * (d * i - f * g) + c * (d * h - e * g);
}
