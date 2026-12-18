namespace Mayday.Domain.MotionPlanning.Internal.Gait;

/// <summary>
/// The state of a motion along one axis at one moment: its position, velocity and acceleration, in SI units of
/// whatever the axis measures (metres, metres per second, radians per second, ...).
/// </summary>
public readonly record struct AxisState(double Position, double Velocity, double Acceleration)
{
    /// <summary>At rest at the given position.</summary>
    public static AxisState RestingAt(double position) => new(position, 0, 0);
}

/// <summary>
/// A minimum-jerk motion along one axis: from a start position, velocity and acceleration to an end position at
/// rest, over a duration. It is the smoothest such motion: its acceleration changes continuously. Started from rest,
/// it peaks at 15/8 of its average speed, halfway.
/// </summary>
public sealed record MinimumJerk
{
    // The quintic p(t) = C0 + C1 t + C2 t² + C3 t³ + C4 t⁴ + C5 t⁵, whose position, velocity and acceleration
    // match the start at t = 0 and the end at rest at t = Duration.
    readonly double _c0, _c1, _c2, _c3, _c4, _c5;

    MinimumJerk(double end, double durationSeconds, double c0, double c1, double c2, double c3, double c4, double c5)
    {
        End = end;
        DurationSeconds = durationSeconds;
        (_c0, _c1, _c2, _c3, _c4, _c5) = (c0, c1, c2, c3, c4, c5);
    }

    /// <summary>The position the motion ends at, at rest.</summary>
    public double End { get; }

    /// <summary>How long the motion takes, in seconds; zero for a motion already at rest.</summary>
    public double DurationSeconds { get; }

    /// <summary>Already at rest at <paramref name="position"/>: every sample is that position at rest.</summary>
    public static MinimumJerk AtRest(double position) => new(position, 0, position, 0, 0, 0, 0, 0);

    /// <summary>
    /// The motion from <paramref name="start"/> to <paramref name="end"/> at rest, over the duration.
    /// </summary>
    /// <exception cref="ArgumentOutOfRangeException">A duration of zero or less.</exception>
    public static MinimumJerk From(AxisState start, double end, double durationSeconds)
    {
        if (durationSeconds <= 0)
            throw new ArgumentOutOfRangeException(nameof(durationSeconds), durationSeconds, "Must be above zero.");

        var (p0, v0, a0) = start;
        var h = end - p0;
        var t = durationSeconds;

        // The standard quintic boundary solution, with zero end velocity and acceleration.
        return new MinimumJerk(
            end,
            t,
            c0: p0,
            c1: v0,
            c2: a0 / 2,
            c3: (20 * h - 12 * v0 * t - 3 * a0 * t * t) / (2 * Math.Pow(t, 3)),
            c4: (-30 * h + 16 * v0 * t + 3 * a0 * t * t) / (2 * Math.Pow(t, 4)),
            c5: (12 * h - 6 * v0 * t - a0 * t * t) / (2 * Math.Pow(t, 5)));
    }

    /// <summary>
    /// The state <paramref name="timeSeconds"/> after the start: the start's state before it, and the end at rest
    /// from <see cref="DurationSeconds"/> on.
    /// </summary>
    public AxisState Sample(double timeSeconds)
    {
        if (timeSeconds >= DurationSeconds)
            return AxisState.RestingAt(End);

        var t = Math.Max(timeSeconds, 0);
        var position = _c0 + t * (_c1 + t * (_c2 + t * (_c3 + t * (_c4 + t * _c5))));
        var velocity = _c1 + t * (2 * _c2 + t * (3 * _c3 + t * (4 * _c4 + t * 5 * _c5)));
        var acceleration = 2 * _c2 + t * (6 * _c3 + t * (12 * _c4 + t * 20 * _c5));

        return new AxisState(position, velocity, acceleration);
    }
}
