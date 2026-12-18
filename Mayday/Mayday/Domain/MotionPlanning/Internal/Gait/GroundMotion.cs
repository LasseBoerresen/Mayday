using LanguageExt;
using RobotDomain.Geometry;
using UnitsNet;
using static LanguageExt.Prelude;
using Length = UnitsNet.Length;

namespace Mayday.Domain.MotionPlanning.Internal.Gait;

/// <summary>
/// How the ground moves under the walking body, seen in the ground frame, which moves and yaws with the body: the
/// exact planar rigid motion of a constant twist. A point fixed on the floor circles the twist's centre of rotation
/// at the opposite turn rate, or moves straight back against the twist when it does not turn. Uses the twist's x, y
/// and yaw only; a point's z is kept.
/// </summary>
public static class GroundMotion
{
    /// <summary>
    /// Where a point fixed on the floor, at <paramref name="groundPoint"/> now, is after the body has moved at
    /// <paramref name="twist"/> for <paramref name="duration"/>.
    /// </summary>
    public static Xyz Moved(Xyz groundPoint, Twist twist, TimeSpan duration) =>
        Moved(groundPoint, twist, duration.TotalSeconds);

    static Xyz Moved(Xyz groundPoint, Twist twist, double t)
    {
        // Computed in double from metres with Math.Cos and Math.Sin, not through Transform and Q, which rotate in
        // float: every grounded foot gets the same motion, so their distances to each other stay exact up to rounding.
        // The point obeys dp/dt = -v - w × p, whose solution is p(t) = R(-θ) p0 - A v with θ = w t and
        // A = ∫0..t R(-w u) du = [[s, c], [-c, s]], s = sin(θ) / w, c = (1 - cos θ) / w. Writing 1 - cos θ as
        // 2 sin²(θ/2) keeps both exact as w nears zero, where they tend to t and 0.
        var (vx, vy, w) = AxesOf(twist);
        var theta = w * t;
        var (sin, cos) = (Math.Sin(theta), Math.Cos(theta));
        var s = w == 0 ? t : sin / w;
        var c = w == 0 ? 0 : 2 * Math.Pow(Math.Sin(theta / 2), 2) / w;
        var (px, py) = (groundPoint.X.Meters, groundPoint.Y.Meters);

        return groundPoint with
        {
            X = Length.FromMeters(cos * px + sin * py - (s * vx + c * vy)),
            Y = Length.FromMeters(-sin * px + cos * py - (-c * vx + s * vy)),
        };
    }

    /// <summary>
    /// The velocity of the floor under <paramref name="groundPoint"/>, relative to the body moving at
    /// <paramref name="twist"/>: −(vx − ω·y, vy + ω·x), with ω in radians per second. Its z is zero.
    /// </summary>
    public static XyzSpeed Drift(Xyz groundPoint, Twist twist)
    {
        var (vx, vy, w) = AxesOf(twist);
        var (px, py) = (groundPoint.X.Meters, groundPoint.Y.Meters);

        return new XyzSpeed(
            Speed.FromMetersPerSecond(-(vx - w * py)),
            Speed.FromMetersPerSecond(-(vy + w * px)),
            Speed.Zero);
    }

    /// <summary>The magnitude of <see cref="Drift"/>.</summary>
    public static Speed DriftSpeed(Xyz groundPoint, Twist twist)
    {
        var drift = Drift(groundPoint, twist);
        var (x, y) = (drift.X.MetersPerSecond, drift.Y.MetersPerSecond);
        return Speed.FromMetersPerSecond(Math.Sqrt(x * x + y * y));
    }

    /// <summary>
    /// The point on the ground that does not drift: (−vy / ω, vx / ω). None when the twist does not turn, where it
    /// lies infinitely far away.
    /// </summary>
    public static Option<Xyz> CentreOfRotation(Twist twist)
    {
        var (vx, vy, w) = AxesOf(twist);

        return w == 0 ? None : Some(new Xyz(-vy / w, vx / w, 0));
    }

    /// <summary>
    /// The points a floor point at <paramref name="start"/> passes along its drift path, every
    /// <paramref name="step"/> of path length, following the arc when the twist turns: without end, lazily, the start
    /// itself not included. Empty when the point does not drift.
    /// </summary>
    public static IEnumerable<Xyz> March(Xyz start, Twist twist, Length step)
    {
        // Along a circle, or a line, the drift speed is constant, so each step is the same rigid motion.
        var speed = DriftSpeed(start, twist);
        if (speed.MetersPerSecond == 0)
            yield break;

        // In seconds, not a TimeSpan, whose whole ticks would make the steps uneven.
        var seconds = step.Meters / speed.MetersPerSecond;
        var point = start;
        while (true)
        {
            point = Moved(point, twist, seconds);
            yield return point;
        }
    }

    /// <summary>The twist with its x, y and yaw reversed: the drift path walked backward.</summary>
    public static Twist Reversed(Twist twist) =>
        new(
            new XyzSpeed(-twist.Xyz.X, -twist.Xyz.Y, twist.Xyz.Z),
            new RpySpeed(twist.Rpy.R, twist.Rpy.P, -twist.Rpy.Y));

    static (double Vx, double Vy, double W) AxesOf(Twist twist) =>
        (twist.Xyz.X.MetersPerSecond, twist.Xyz.Y.MetersPerSecond, twist.Rpy.Y.RadiansPerSecond);
}
