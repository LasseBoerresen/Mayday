using UnitsNet;

namespace Mayday.Domain.MotionPlanning.Internal.Gait;

/// <summary>How long a step a drifting leg takes: longer the faster its foot drifts, up to the leg's room.</summary>
public static class StepLength
{
    /// <summary>
    /// The step length for a foot drifting at <paramref name="driftSpeed"/> with room for steps up to
    /// <paramref name="longestStep"/>: <c>longestStep · v / (v + VHalf)</c>, raised to
    /// <see cref="WalkingParameters.MinimumStep"/> when the room allows, and never above
    /// <paramref name="longestStep"/>, even when that is shorter than the minimum. Zero when the foot does not drift.
    /// </summary>
    public static Length For(Speed driftSpeed, Length longestStep, WalkingParameters parameters)
    {
        if (driftSpeed <= Speed.Zero)
            return Length.Zero;

        var v = driftSpeed.MetersPerSecond;
        var curve = longestStep * (v / (v + parameters.VHalf.MetersPerSecond));
        var atLeastMinimum = curve > parameters.MinimumStep ? curve : parameters.MinimumStep;

        return atLeastMinimum < longestStep ? atLeastMinimum : longestStep;
    }
}
