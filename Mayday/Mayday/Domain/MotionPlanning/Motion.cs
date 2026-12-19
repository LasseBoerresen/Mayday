using RobotDomain.Geometry;
using UnitsNet;

namespace Mayday.Domain.MotionPlanning;

/// <param name="Twist">Movement away from the current spot.</param>
/// <param name="Lean">Pose of the thorax relative to the ground.</param>
/// <param name="StanceRadius">
/// The stance width: the mean distance of the footprints from the thorax origin,
/// not from the individual coxa motor mounts. The footprints keep one layout,
/// scaled about the thorax origin to this width (<see cref="Stance.GetFootprintInGroundFrameFor"/>).
/// </param>
public record Motion(Twist Twist, Transform Lean, Length StanceRadius)
{
    public static Motion StandingStill => 
        new(    
            Twist: Twist.Zero,
            Lean: Transform.Zero with { Xyz = Xyz.Zero with { Z = Length.FromMeters(0.08) } },
            StanceRadius: Stance.DefaultStanceRadius);
}