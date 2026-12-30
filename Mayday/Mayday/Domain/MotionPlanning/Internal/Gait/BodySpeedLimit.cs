using LanguageExt;
using RobotDomain.Geometry;
using UnitsNet;
using static LanguageExt.Prelude;
using Length = UnitsNet.Length;

namespace Mayday.Domain.MotionPlanning.Internal.Gait;

/// <summary>
/// How fast the body may move for its grounded feet to stay in their hard regions: the share of the commanded twist,
/// and the leg that set it.
/// </summary>
/// <param name="Factor">The share of the commanded twist the body may move at, from 0 to 1.</param>
/// <param name="LimitingLeg">The leg with the least room for its drift; none when no leg limits the body.</param>
public sealed record BodySpeedLimit(double Factor, Option<MaydayLegId> LimitingLeg)
{
    /// <summary>No limit: the whole commanded twist, set by no leg.</summary>
    public static BodySpeedLimit None { get; } = new(1, Option<MaydayLegId>.None);

    /// <summary>What a foot keeps to its edge, for what the drift straight on does not foresee, such as a lean on its way.</summary>
    public static Length Margin { get; } = Length.FromMeters(0.005);

    /// <summary>
    /// The largest share of <paramref name="commanded"/> at which every grounded foot has room, short of its hard
    /// region's edge by <see cref="Margin"/>, to drift for the longest swing and then for as long as the body takes to
    /// brake to rest from that share. The body thus slows as a foot nears its edge. A leg that does not drift does not
    /// limit.
    /// </summary>
    /// <param name="groundedLegs">
    /// Each grounded leg's travel to its hard region's edge along its drift path, and its drift speed at
    /// <paramref name="commanded"/>.
    /// </param>
    /// <param name="commanded">The twist the body would move at without a limit.</param>
    /// <param name="parameters">
    /// The longest swing, which a foot that waits to lift may need to wait out, and the twist ramp's accelerations.
    /// </param>
    public static BodySpeedLimit For(
        IEnumerable<(MaydayLegId LegId, Length HardTravel, Speed DriftSpeed)> groundedLegs,
        Twist commanded,
        WalkingParameters parameters)
    {
        var braking = LongestBraking(commanded, parameters);
        return groundedLegs
            .Where(l => l.DriftSpeed > Speed.Zero)
            .Select(l => new BodySpeedLimit(
                Math.Clamp(FactorFor(l.HardTravel, l.DriftSpeed, braking, parameters), 0, 1), Some(l.LegId)))
            .Where(l => l.Factor < 1)
            .OrderBy(l => l.Factor)
            .FirstOrDefault() ?? None;
    }

    // The time to brake from the whole commanded twist, as TwistRamp plans it but for its shortest duration.
    static TimeSpan LongestBraking(Twist commanded, WalkingParameters parameters)
    {
        var speed = Speed.FromMetersPerSecond(
            double.Hypot(commanded.Xyz.X.MetersPerSecond, commanded.Xyz.Y.MetersPerSecond));
        var turn = RotationalSpeed.FromRadiansPerSecond(Math.Abs(commanded.Rpy.Y.RadiansPerSecond));
        return TimeSpan.FromSeconds(Math.Max(
            speed.MetersPerSecond / parameters.AverageLinearAcceleration.MetersPerSecondSquared,
            turn.RadiansPerSecond / parameters.AverageAngularAcceleration.RadiansPerSecondSquared));
    }

    // The factor f at which a foot uses up its room, in the time t it lasts at the whole commanded twist:
    // f · (swing + brake / 2) = t, where braking from f takes brake = max(least, f · braking), and a minimum-jerk ramp
    // to rest moves the foot half as far as going on would. Each of the two gives an f; the smaller holds for both.
    static double FactorFor(Length travel, Speed drift, TimeSpan braking, WalkingParameters parameters)
    {
        // Plain seconds, kept inside this method: UnitsNet has no square of a time, and a TimeSpan rounds to 100 ns.
        var t = (UnitMath.Max(travel, Margin) - Margin).Meters / drift.MetersPerSecond;
        var swing = parameters.MaxSwingDuration.TotalSeconds;
        var atLeastBraking = t / (swing + parameters.MinRampDuration.TotalSeconds / 2);
        var b = braking.TotalSeconds;
        return Math.Min(atLeastBraking, (Math.Sqrt(swing * swing + 2 * b * t) - swing) / b);
    }
}
