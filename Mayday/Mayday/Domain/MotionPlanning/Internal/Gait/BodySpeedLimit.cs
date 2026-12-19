using LanguageExt;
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

    /// <summary>
    /// How far a foot can move relative to the body while it brakes to rest from
    /// <see cref="WalkingParameters.MaxSpeed"/> and <see cref="WalkingParameters.MaxTurnRate"/>: half the speed, plus
    /// half the turn rate times <paramref name="farthestFootprint"/>, over the twist ramp's duration from that twist to
    /// zero.
    /// </summary>
    /// <param name="parameters">The twist cap and the ramp's accelerations.</param>
    /// <param name="farthestFootprint">How far from the thorax origin the farthest footprint lies.</param>
    public static Length BrakingAllowance(WalkingParameters parameters, Length farthestFootprint)
    {
        // The ramp to rest lasts as TwistRamp plans it. A minimum-jerk ramp from v to rest covers v·T/2, as a linear
        // one would; the farthest foot moves at the speed plus the turn rate times its distance.
        var rampDuration = new[]
        {
            parameters.MinRampDuration,
            TimeSpan.FromSeconds(
                parameters.MaxSpeed.MetersPerSecond / parameters.AverageLinearAcceleration.MetersPerSecondSquared),
            TimeSpan.FromSeconds(
                parameters.MaxTurnRate.RadiansPerSecond / parameters.AverageAngularAcceleration.RadiansPerSecondSquared),
        }.Max();
        var footSpeed = parameters.MaxSpeed
            + Speed.FromMetersPerSecond(parameters.MaxTurnRate.RadiansPerSecond * farthestFootprint.Meters);

        return Length.FromMeters(footSpeed.MetersPerSecond * rampDuration.TotalSeconds / 2);
    }

    /// <summary>
    /// The smallest factor over the grounded legs: for a leg with <c>T</c> of travel left to its hard region's edge
    /// along its drift path, drifting at <c>v</c> at the commanded twist, the factor is
    /// <c>(T − brakingAllowance) / (v · MaxSwingDuration)</c>, clamped to 0..1. A leg that does not drift does not
    /// limit. The body thus slows in proportion as a foot nears its edge, keeping the braking allowance as margin.
    /// </summary>
    /// <param name="groundedLegs">Each grounded leg's travel to its hard region's edge and its drift speed.</param>
    /// <param name="brakingAllowance">The margin kept for braking; see <see cref="BrakingAllowance"/>.</param>
    /// <param name="parameters">The longest swing, which a foot that waits to lift may need to wait out.</param>
    public static BodySpeedLimit For(
        IEnumerable<(MaydayLegId LegId, Length HardTravel, Speed DriftSpeed)> groundedLegs,
        Length brakingAllowance,
        WalkingParameters parameters) =>
        groundedLegs
            .Where(l => l.DriftSpeed > Speed.Zero)
            .Select(l => new BodySpeedLimit(
                Math.Clamp(
                    (l.HardTravel - brakingAllowance).Meters
                    / (l.DriftSpeed.MetersPerSecond * parameters.MaxSwingDuration.TotalSeconds),
                    0,
                    1),
                Some(l.LegId)))
            .Where(l => l.Factor < 1)
            .OrderBy(l => l.Factor)
            .FirstOrDefault() ?? None;
}
