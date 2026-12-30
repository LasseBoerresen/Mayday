using LanguageExt;
using RobotDomain.Geometry;
using UnitsNet;
using Length = UnitsNet.Length;

namespace Mayday.Domain.MotionPlanning.Internal.Gait;

/// <summary>
/// How the applied lean moves toward the goal's lean, one tick at a time: along a straight path, within the lean rate
/// limits, and held where a further step would leave a foot without reach or no leg room to lift.
/// </summary>
public static class LeanLimiter
{
    /// <summary>
    /// The lean after one tick of <paramref name="dt"/>, and whether it was held: the <see cref="Step"/> toward
    /// <paramref name="goal"/>, applied only if no grounded foot is held in the air, more than
    /// <see cref="WalkingParameters.SettleTolerance"/> up, and, at that lean, every grounded foot and every remaining sample of every
    /// swing (every <paramref name="sampleInterval"/> and at its landing) lies in its leg's hard region, and the centre
    /// of mass stays at least <see cref="WalkingParameters.StabilityMargin"/> inside the support area of the grounded
    /// feet less <paramref name="nextToLift"/>, so that leg can still lift, or moves farther inside it than at
    /// <paramref name="applied"/>. Otherwise <paramref name="applied"/> is held. A lean already at its goal is not held.
    /// </summary>
    /// <param name="applied">The lean applied now.</param>
    /// <param name="goal">The lean to reach.</param>
    /// <param name="arrivesIn">How long from now the goal should be reached.</param>
    /// <param name="dt">How long the tick lasts.</param>
    /// <param name="legs">Each leg's state, grounded or swinging, in the ground frame.</param>
    /// <param name="nextToLift">
    /// The grounded leg most urgent to lift, left out of the support area; none to keep every grounded foot.
    /// </param>
    /// <param name="regions">Where each leg can put its foot.</param>
    /// <param name="parameters">The lean rates, the stability margin and the centre of mass.</param>
    /// <param name="sampleInterval">How often a swing is checked.</param>
    public static (Transform Lean, bool Held) Next(
        Transform applied,
        Transform goal,
        TimeSpan arrivesIn,
        TimeSpan dt,
        IReadOnlyDictionary<MaydayLegId, LegState> legs,
        Option<MaydayLegId> nextToLift,
        LegRegions regions,
        WalkingParameters parameters,
        TimeSpan sampleInterval)
    {
        var candidate = Step(applied, goal, arrivesIn, dt, parameters);
        if (candidate == applied)
            return (applied, false);

        return Allows(applied, candidate, legs, nextToLift, regions, parameters, sampleInterval)
            ? (candidate, false)
            : (applied, true);
    }

    /// <summary>
    /// The lean one tick of <paramref name="dt"/> on from <paramref name="applied"/>, along the straight path, in
    /// position and rotation, that reaches <paramref name="goal"/> in <paramref name="arrivesIn"/>: at most
    /// <see cref="WalkingParameters.LeanShiftRate"/> and <see cref="WalkingParameters.LeanRotationRate"/> allow, and
    /// the goal itself once it is due.
    /// </summary>
    public static Transform Step(
        Transform applied, Transform goal, TimeSpan arrivesIn, TimeSpan dt, WalkingParameters parameters)
    {
        var onPath = arrivesIn <= dt ? 1.0 : dt / arrivesIn;
        var candidate = applied.InDirectionTo(goal, onPath);
        var shift = (candidate.Xyz - applied.Xyz).Length;
        var rotation = (candidate - applied).Q.Angle;
        var largestShift = Length.FromMeters(parameters.LeanShiftRate.MetersPerSecond * dt.TotalSeconds);
        var largestRotation = parameters.LeanRotationRate * dt;
        var withinRates = Math.Min(
            1.0,
            Math.Min(
                shift > largestShift ? largestShift / shift : 1.0,
                rotation > largestRotation ? largestRotation / rotation : 1.0));

        if (withinRates < 1.0)
            return applied.InDirectionTo(goal, onPath * withinRates);

        // The goal itself, not a sum that ends a rounding error off it: a goal at the low body height is not below it.
        return onPath == 1.0 ? goal : candidate;
    }

    static bool Allows(
        Transform applied,
        Transform lean,
        IReadOnlyDictionary<MaydayLegId, LegState> legs,
        Option<MaydayLegId> nextToLift,
        LegRegions regions,
        WalkingParameters parameters,
        TimeSpan sampleInterval)
    {
        // The body does not rise on some feet while others have yet to step down.
        if (legs.Values.Any(l => l is GroundedLeg g && g.Position.Z > parameters.SettleTolerance))
            return false;

        // A leg is either grounded or swinging.
        var inReach = legs.All(l => l.Value is GroundedLeg g
            ? regions.InHard(l.Key, LegFrame.ViewOf(l.Key, lean)(g.Position))
            : ((SwingingLeg)l.Value).Swing.PositionsFrom(((SwingingLeg)l.Value).SinceLift, sampleInterval)
                .Select(LegFrame.ViewOf(l.Key, lean))
                .All(p => regions.InHard(l.Key, p)));
        if (!inReach)
            return false;

        var support = SupportArea.Of(legs
            .Where(l => l.Value is GroundedLeg && !nextToLift.Exists(n => n == l.Key))
            .Select(l => ((GroundedLeg)l.Value).Position));
        // A lean already short of the margin, as one may be once a leg has lifted, may still move away from the edge.
        var margin = support.SignedDistance(Stability.CenterOfMass(lean, parameters));
        return margin >= parameters.StabilityMargin
            || margin > support.SignedDistance(Stability.CenterOfMass(applied, parameters));
    }
}
