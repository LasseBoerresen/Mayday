using UnitsNet;

namespace Mayday.Domain;

public record JointLimits(
    Angle CoxaMin,
    Angle CoxaMax,
    Angle FemurMin,
    Angle FemurMax,
    Angle TibiaMin,
    Angle TibiaMax,
    RotationalSpeed SpeedMax)
{
    /// <remarks>
    /// Ballpark guesstimated angle limits, please fix from 3d model.
    /// </remarks>
    public static readonly JointLimits Defaults = new(
        CoxaMin: Angle.FromRevolutions(-0.125),
        CoxaMax: Angle.FromRevolutions(0.125),
        FemurMin: Angle.FromRevolutions(-0.4),
        FemurMax: Angle.FromRevolutions(0.4),
        TibiaMin: Angle.FromRevolutions(-0.4),
        TibiaMax: Angle.FromRevolutions(0.4),
        // The actuators' own top speed: an XL430's no-load speed at the 12 V supply (61 rev/min) and its default
        // Velocity Limit (265 × 0.229 rev/min). Unlimited, the motors reset on big, fast moves, perhaps because the
        // supply's voltage drops; lower this again if they do.
        SpeedMax: RotationalSpeed.FromRevolutionsPerSecond(1));
}
