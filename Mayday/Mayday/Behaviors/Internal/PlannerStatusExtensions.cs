using Mayday.Domain.MotionPlanning;
using UnitsNet;

namespace Mayday.Behaviors.Internal;

/// <summary>What behaviors read from the planner's status.</summary>
public static class PlannerStatusExtensions
{
    static readonly Length HeightTolerance = Length.FromMeters(0.001);

    /// <summary>Whether the applied lean is within 0.001 m of the height of <paramref name="motion"/>'s.</summary>
    public static bool HasReachedHeightOf(this MaydayPlannerStatus status, Motion motion) =>
        status.AppliedLean.Exists(lean => (lean.Xyz.Z - motion.Lean.Xyz.Z).Abs() <= HeightTolerance);
}
