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
    // 0.12 m up (MAY-167): at the narrow default stance, a lower body bends the femurs toward the body, into the edge
    // of the legs' hard regions, and puts a longer lever on the tibias. At 0.11 m or 0.13 m some walking tests fail.
    public static Motion StandingStill => 
        new(    
            Twist: Twist.Zero,
            Lean: Transform.Zero with { Xyz = Xyz.Zero with { Z = Length.FromMeters(0.12) } },
            StanceRadius: Stance.DefaultStanceRadius);
}