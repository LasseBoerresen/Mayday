using RobotDomain.Geometry;
using UnitsNet;
using Length = UnitsNet.Length;

namespace Mayday.Domain.MotionPlanning.Internal.Gait;

/// <summary>How the applied lean moves toward the goal's lean, one tick at a time.</summary>
public static class LeanLimiter
{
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

        return withinRates == 1.0 ? candidate : applied.InDirectionTo(goal, onPath * withinRates);
    }
}
