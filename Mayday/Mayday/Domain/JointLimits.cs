using UnitsNet;

namespace Mayday.Domain;

public record JointLimits(
    Angle CoxaMin,
    Angle CoxaMax,
    Angle FemurMin,
    Angle FemurMax,
    Angle TibiaMin,
    Angle TibiaMax)
{
    /// <remarks>
    /// Ballpark guesstimated angle limits, please fix from 3d model.
    /// </remarks>
    public static JointLimits Defaults = new(
        CoxaMin: Angle.FromRevolutions(-0.125),
        CoxaMax: Angle.FromRevolutions(0.125),
        FemurMin: Angle.FromRevolutions(-0.4),
        FemurMax: Angle.FromRevolutions(0.4),
        TibiaMin: Angle.FromRevolutions(-0.4),
        TibiaMax: Angle.FromRevolutions(0.4));
}
