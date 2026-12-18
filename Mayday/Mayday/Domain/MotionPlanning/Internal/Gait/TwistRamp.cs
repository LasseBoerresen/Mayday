using RobotDomain.Geometry;
using UnitsNet;

namespace Mayday.Domain.MotionPlanning.Internal.Gait;

/// <summary>
/// A smooth change of the body's twist toward a target, over x, y and yaw: a minimum-jerk ramp per axis, re-planned
/// from the current twist and its derivatives only when the target changes. Its twist never jumps and its
/// acceleration changes continuously; when the plan ends, the twist is exactly the target with zero derivatives.
/// Immutable; time advances only through <see cref="Next"/>.
/// </summary>
/// <remarks>A twist's z, roll and pitch are ignored: the ramp's twist has them at zero.</remarks>
public sealed record TwistRamp
{
    // Per axis in SI units: x and y in metres per second, yaw in radians per second. The axes and their sampled
    // state stay private as plain doubles: re-planning needs each axis' jerk, and UnitsNet has no rotational jerk
    // quantity. One could be added in RobotDomain, plugged into UnitsNet, but that was left out of scope here; the
    // ramp exposes only typed twists and accelerations.
    readonly MinimumJerk _x, _y, _yaw;

    TwistRamp(MinimumJerk x, MinimumJerk y, MinimumJerk yaw, TimeSpan elapsed)
    {
        (_x, _y, _yaw) = (x, y, yaw);
        Elapsed = elapsed;
    }

    /// <summary>A ramp at rest at zero twist.</summary>
    public static TwistRamp AtRest { get; } =
        new(MinimumJerk.AtRest(0), MinimumJerk.AtRest(0), MinimumJerk.AtRest(0), TimeSpan.Zero);

    /// <summary>The twist the plan ends at.</summary>
    public Twist Target => ToTwist(_x.End, _y.End, _yaw.End);

    /// <summary>How long the plan takes from its start.</summary>
    // The axes share one duration.
    public TimeSpan Duration => TimeSpan.FromSeconds(_x.DurationSeconds);

    /// <summary>The time since the plan started, at most <see cref="Duration"/>.</summary>
    public TimeSpan Elapsed { get; }

    /// <summary>The twist now, at <see cref="Elapsed"/>.</summary>
    public Twist Twist
    {
        get
        {
            var (x, y, yaw) = Sample();
            return ToTwist(x.Position, y.Position, yaw.Position);
        }
    }

    /// <summary>
    /// How fast <see cref="Twist"/> changes now, at <see cref="Elapsed"/>; zero once the plan has ended.
    /// </summary>
    public TwistAcceleration Acceleration
    {
        get
        {
            var (x, y, yaw) = Sample();
            return new TwistAcceleration(
                UnitsNet.Acceleration.FromMetersPerSecondSquared(x.Velocity),
                UnitsNet.Acceleration.FromMetersPerSecondSquared(y.Velocity),
                RotationalAcceleration.FromRadiansPerSecondSquared(yaw.Velocity));
        }
    }

    /// <summary>True when the plan has ended at a zero twist.</summary>
    public bool IsAtRest => Elapsed >= Duration && _x.End == 0 && _y.End == 0 && _yaw.End == 0;

    // A plan from the given per-axis state to the target. Its duration is the longest of MinRampDuration, the change
    // of linear speed over AverageLinearAcceleration, and the change of turning speed over AverageAngularAcceleration.
    static TwistRamp Start((AxisState X, AxisState Y, AxisState Yaw) from, Twist target, WalkingParameters parameters)
    {
        var (x, y, yaw) = AxesOf(target);
        var linearChange = Math.Sqrt(Math.Pow(x - from.X.Position, 2) + Math.Pow(y - from.Y.Position, 2));
        var angularChange = Math.Abs(yaw - from.Yaw.Position);
        var durationSeconds = Math.Max(
            parameters.MinRampDuration.TotalSeconds,
            Math.Max(
                linearChange / parameters.AverageLinearAcceleration.MetersPerSecondSquared,
                angularChange / parameters.AverageAngularAcceleration.RadiansPerSecondSquared));

        return new TwistRamp(
            MinimumJerk.From(from.X, x, durationSeconds),
            MinimumJerk.From(from.Y, y, durationSeconds),
            MinimumJerk.From(from.Yaw, yaw, durationSeconds),
            TimeSpan.Zero);
    }

    // The twist and its first two time derivatives, per axis, at Elapsed.
    (AxisState X, AxisState Y, AxisState Yaw) Sample()
    {
        // Past the end even when the duration rounds down to whole TimeSpan ticks.
        var t = Elapsed >= Duration ? double.PositiveInfinity : Elapsed.TotalSeconds;
        return (_x.Sample(t), _y.Sample(t), _yaw.Sample(t));
    }

    /// <summary>
    /// The ramp one tick of <paramref name="duration"/> later. When <paramref name="target"/> differs from
    /// <see cref="Target"/>, it first re-plans toward it from the current twist, acceleration and jerk, so all three
    /// stay continuous; otherwise it keeps its plan. A new plan lasts the longest of
    /// <see cref="WalkingParameters.MinRampDuration"/>, the change of linear speed over
    /// <see cref="WalkingParameters.AverageLinearAcceleration"/>, and the change of turning speed over
    /// <see cref="WalkingParameters.AverageAngularAcceleration"/>.
    /// </summary>
    public TwistRamp Next(Twist target, TimeSpan duration, WalkingParameters parameters)
    {
        var (x, y, yaw) = AxesOf(target);
        var plan = x == _x.End && y == _y.End && yaw == _yaw.End ? this : Start(Sample(), target, parameters);
        var elapsed = plan.Elapsed + duration;

        return new TwistRamp(plan._x, plan._y, plan._yaw, elapsed < plan.Duration ? elapsed : plan.Duration);
    }

    static (double X, double Y, double Yaw) AxesOf(Twist twist) =>
        (twist.Xyz.X.MetersPerSecond, twist.Xyz.Y.MetersPerSecond, twist.Rpy.Y.RadiansPerSecond);

    static Twist ToTwist(double x, double y, double yaw) =>
        new(
            new XyzSpeed(Speed.FromMetersPerSecond(x), Speed.FromMetersPerSecond(y), Speed.Zero),
            new RpySpeed(RotationalSpeed.Zero, RotationalSpeed.Zero, RotationalSpeed.FromRadiansPerSecond(yaw)));
}

/// <summary>How fast a <see cref="TwistRamp"/>'s twist changes, along x and y and about yaw.</summary>
public sealed record TwistAcceleration(Acceleration X, Acceleration Y, RotationalAcceleration Yaw);
