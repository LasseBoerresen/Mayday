using System.Numerics;
using Generic;
using Mayday.Domain.MotionPlanning;
using RobotDomain.Geometry;
using UnitsNet;

namespace Mayday.Behaviors.Internal;

/// <summary>
/// How the sway behavior picks its next lean goal: a random lean anywhere within a reach budget.
/// </summary>
public static class SwayStep
{
    /// <summary>
    /// A random lean within <paramref name="budget"/>, drawn from <paramref name="random"/>: uniform over all leans
    /// whose share of the budget (<see cref="ReachBudget.Of"/>) is at most one, so most lie near its edge. Its
    /// rotation is unit length. The same seed gives the same targets.
    /// </summary>
    public static Transform RandomTarget(Random random, ReachBudget budget)
    {
        // Xyz.Random and Q.Random draw from their own unseeded generators; drawing here from the caller's generator
        // makes a sway reproducible in tests.
        // A lean is a point in six dimensions: its shift and its rotation vector (axis times angle). Rejecting draws
        // from the box around the budget that fall outside it leaves points uniform within the budget. About one draw
        // in seventy is kept.
        while (true)
        {
            var shift = RandomPointInCube(random);
            var rotationVector = RandomPointInCube(random);
            var share = shift.Length() + rotationVector.Length();

            if (share <= 1f && rotationVector.Length() > 1e-6f)
                return new Transform(
                    budget.Center + new Xyz(
                        budget.MaxShift * shift.X, budget.MaxShift * shift.Y, budget.MaxShift * shift.Z),
                    Q.FromAxisAngle(
                        Vector3.Normalize(rotationVector), budget.MaxRotation * rotationVector.Length()));
        }
    }

    static Vector3 RandomPointInCube(Random random) =>
        new(
            (float)random.NextDoubleNeg1ToPos1(),
            (float)random.NextDoubleNeg1ToPos1(),
            (float)random.NextDoubleNeg1ToPos1());
}
