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
        // The speed limit cannot be high or infinite, otherwise the motors reset on big movements, perhaps because
        // of the power supply's voltage drop. 0.5 rev/s seems to work; a stronger supply may allow more.
        SpeedMax: RotationalSpeed.FromRevolutionsPerSecond(0.5));
}
