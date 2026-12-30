using LanguageExt;
using RobotDomain.Geometry;
using UnitsNet;
using static LanguageExt.Prelude;
using Length = UnitsNet.Length;

namespace Mayday.Domain.MotionPlanning.Internal.Gait;

/// <summary>
/// The path of one swinging foot in the ground frame, from its lift point to its landing point on the ground:
/// minimum-jerk along the straight chord between them, while it rises and falls by a minimum-jerk profile to its
/// lift height, peaking halfway through. A foot that lifts from above the ground, as one of a sitting robot may, rises no
/// higher than it hangs if that is above the lift height. Immutable; a re-aim gives a new path with the same duration.
/// </summary>
public sealed record SwingPath
{
    // Horizontal axes in metres, re-planned from HorizontalStart on by a re-aim; the height keeps its timeline.
    readonly MinimumJerk _x, _y;
    readonly TimeSpan _horizontalStart;

    // Metres per second: well below anything a foot does, well above rounding at rest.
    const double ReversalTolerance = 1e-9;

    SwingPath(
        Xyz lift, Xyz landing, TimeSpan duration, Length height, MinimumJerk x, MinimumJerk y, TimeSpan horizontalStart)
    {
        (Lift, Landing, Duration, Height) = (lift, landing, duration, height);
        (_x, _y, _horizontalStart) = (x, y, horizontalStart);
    }

    /// <summary>Where the foot lifts, on the ground or above it.</summary>
    public Xyz Lift { get; }

    /// <summary>Where the foot lands, on the ground.</summary>
    public Xyz Landing { get; }

    /// <summary>How long the swing takes, from lift to landing.</summary>
    public TimeSpan Duration { get; }

    /// <summary>How high the foot rises, halfway through.</summary>
    public Length Height { get; }

    /// <summary>
    /// A swing from <paramref name="lift"/> to <paramref name="landing"/> over <paramref name="duration"/>, rising
    /// to <see cref="WalkingParameters.LiftHeight"/>, or staying at the lift point's height until halfway if that is higher.
    /// </summary>
    /// <exception cref="ArgumentOutOfRangeException">A duration of zero or less.</exception>
    public static SwingPath Between(Xyz lift, Xyz landing, TimeSpan duration, WalkingParameters parameters) =>
        Between(lift, landing, duration, parameters.LiftHeight);

    /// <summary>As above, rising to <paramref name="liftHeight"/>.</summary>
    /// <exception cref="ArgumentOutOfRangeException">A duration of zero or less.</exception>
    public static SwingPath Between(Xyz lift, Xyz landing, TimeSpan duration, Length liftHeight) =>
        Rising(lift, landing, duration, UnitMath.Max(liftHeight, lift.Z));

    /// <summary>
    /// The nominal duration of a swing over <paramref name="distance"/> by a foot drifting at
    /// <paramref name="driftSpeed"/>: the distance over the larger of
    /// <see cref="WalkingParameters.SwingToDriftRatio"/> times the drift speed and
    /// <see cref="WalkingParameters.SettleSpeed"/>, clamped to
    /// <see cref="WalkingParameters.MinSwingDuration"/>..<see cref="WalkingParameters.MaxSwingDuration"/>.
    /// </summary>
    public static TimeSpan NominalDuration(Length distance, Speed driftSpeed, WalkingParameters parameters)
    {
        var swingSpeed = Math.Max(
            parameters.SwingToDriftRatio * driftSpeed.MetersPerSecond,
            parameters.SettleSpeed.MetersPerSecond);
        var duration = TimeSpan.FromSeconds(distance.Meters / swingSpeed);

        return duration < parameters.MinSwingDuration ? parameters.MinSwingDuration
            : duration > parameters.MaxSwingDuration ? parameters.MaxSwingDuration
            : duration;
    }

    /// <summary>
    /// Where the foot is <paramref name="sinceLift"/> after lifting: the lift point before, the landing point from
    /// <see cref="Duration"/> on. On a swing from <see cref="ReAimed"/>, every time before the re-aim gives where
    /// the foot was at the re-aim, not the path it came along.
    /// </summary>
    public Xyz PositionAt(TimeSpan sinceLift)
    {
        var (x, y) = HorizontalAt(sinceLift);
        return new Xyz(Length.FromMeters(x.Position), Length.FromMeters(y.Position), HeightAt(sinceLift));
    }

    /// <summary>
    /// The share of <see cref="Duration"/> that has passed <paramref name="sinceLift"/>, from 0 to 1.
    /// </summary>
    public double ProgressAt(TimeSpan sinceLift) => Math.Clamp(sinceLift / Duration, 0, 1);

    /// <summary>
    /// Where the foot is from <paramref name="sinceLift"/> on, every <paramref name="interval"/> while it is in the
    /// air, then where it lands.
    /// </summary>
    public IEnumerable<Xyz> PositionsFrom(TimeSpan sinceLift, TimeSpan interval)
    {
        for (var t = sinceLift; t < Duration; t += interval)
            yield return PositionAt(t);
        yield return Landing;
    }

    /// <summary>The same swing, from the start, over the longer <paramref name="duration"/>.</summary>
    public SwingPath Lengthened(TimeSpan duration) => Rising(Lift, Landing, duration, Height);

    /// <summary>
    /// The swing re-aimed at <paramref name="landing"/>, <paramref name="sinceLift"/> after lifting: the rest of
    /// the horizontal path re-planned from the foot's current position, velocity and acceleration, to end at the
    /// new landing point at the same <see cref="Duration"/>; the height keeps its timeline. None, keeping this
    /// swing, when the new landing point is not ahead of the foot's progress along its chord, when no time is left,
    /// or when, sampled every <paramref name="tick"/>, the foot's velocity along its chord would reverse.
    /// </summary>
    public Option<SwingPath> ReAimed(Xyz landing, TimeSpan sinceLift, TimeSpan tick)
    {
        var remaining = Duration - sinceLift;
        var (chordX, chordY) = ((Landing.X - Lift.X).Meters, (Landing.Y - Lift.Y).Meters);
        var chordLength = Math.Sqrt(chordX * chordX + chordY * chordY);
        if (remaining <= TimeSpan.Zero || chordLength == 0)
            return None;

        var (dx, dy) = (chordX / chordLength, chordY / chordLength);
        var (x, y) = HorizontalAt(sinceLift);
        double Along(double px, double py) => (px - Lift.X.Meters) * dx + (py - Lift.Y.Meters) * dy;
        if (Along(landing.X.Meters, landing.Y.Meters) <= Along(x.Position, y.Position))
            return None;

        var newX = MinimumJerk.From(x, landing.X.Meters, remaining.TotalSeconds);
        var newY = MinimumJerk.From(y, landing.Y.Meters, remaining.TotalSeconds);
        var reverses = Samples(remaining, tick)
            .Any(t => newX.Sample(t).Velocity * dx + newY.Sample(t).Velocity * dy < -ReversalTolerance);

        return reverses ? None : Some(new SwingPath(Lift, landing, Duration, Height, newX, newY, sinceLift));
    }

    static SwingPath Rising(Xyz lift, Xyz landing, TimeSpan duration, Length height)
    {
        var seconds = duration.TotalSeconds;
        return new SwingPath(
            lift,
            landing,
            duration,
            height,
            MinimumJerk.From(AxisState.RestingAt(lift.X.Meters), landing.X.Meters, seconds),
            MinimumJerk.From(AxisState.RestingAt(lift.Y.Meters), landing.Y.Meters, seconds),
            TimeSpan.Zero);
    }

    (AxisState X, AxisState Y) HorizontalAt(TimeSpan sinceLift)
    {
        // Past the end even when the duration rounds down to whole TimeSpan ticks.
        var t = sinceLift >= Duration ? double.PositiveInfinity : (sinceLift - _horizontalStart).TotalSeconds;
        return (_x.Sample(t), _y.Sample(t));
    }

    Length HeightAt(TimeSpan sinceLift)
    {
        // A minimum-jerk rise over the first half and a minimum-jerk fall over the second, each from rest.
        if (sinceLift <= TimeSpan.Zero)
            return Lift.Z;
        if (sinceLift >= Duration)
            return Length.Zero;

        var half = Duration.TotalSeconds / 2;
        var t = sinceLift.TotalSeconds;
        var rise = t < half
            ? MinimumJerk.From(AxisState.RestingAt(Lift.Z.Meters), Height.Meters, half).Sample(t)
            : MinimumJerk.From(AxisState.RestingAt(Height.Meters), 0, half).Sample(t - half);

        return Length.FromMeters(rise.Position);
    }

    // Times from now, every tick, through the end, in seconds.
    static IEnumerable<double> Samples(TimeSpan remaining, TimeSpan tick)
    {
        for (var t = TimeSpan.Zero; t < remaining; t += tick)
            yield return t.TotalSeconds;
        yield return remaining.TotalSeconds;
    }
}
