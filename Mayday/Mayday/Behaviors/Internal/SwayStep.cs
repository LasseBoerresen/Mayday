using System.Numerics;
using Generic;
using Mayday.Domain.MotionPlanning;
using RobotDomain.Geometry;
using UnitsNet;

namespace Mayday.Behaviors.Internal;

/// <summary>
/// How the sway behavior picks its next lean goal: a random sway amount added to the previous goal, pulled back
/// towards standing still.
/// </summary>
public static class SwayStep
{
    /// <summary>
    /// The goal after <paramref name="previousGoal"/>: <paramref name="swayAmount"/> applied to its lean, then the lean
    /// moved halfway back to <see cref="Motion.StandingStill"/>'s lean. Twist and stance radius stay.
    /// </summary>
    public static Motion Next(Motion previousGoal, Transform swayAmount)
    {
        // More erratic, because movement is only corrected towards center next
        // time, and corrections can add up with the random movement.
        // var leanTowardsCenter = previousGoal.Lean.InDirectionTo(Motion.StandingStill.Lean, factor: 0.5);
        // var newGoal = previousGoal with { Lean = leanTowardsCenter + swayAmount };

        // More smooth, because random movement and gravity towards center is never in same direction.
        var newRandomGoal = previousGoal with { Lean = previousGoal.Lean + swayAmount };
        var newGoal = newRandomGoal with { Lean = newRandomGoal.Lean.InDirectionTo(Motion.StandingStill.Lean, factor: 0.5) };

        return newGoal;
    }

    /// <summary>
    /// A random sway amount drawn from <paramref name="random"/>: a shift whose every coordinate lies between
    /// −<paramref name="maxShift"/> and +<paramref name="maxShift"/>, and a rotation about a random axis by an angle
    /// between −<paramref name="maxRotation"/> and +<paramref name="maxRotation"/>. The same seed gives the same draws.
    /// </summary>
    public static Transform RandomAmount(Random random, Length maxShift, Angle maxRotation)
    {
        // Xyz.Random and Q.Random draw from their own unseeded generators; drawing here from the caller's generator
        // makes a sway reproducible in tests.
        var shift = new Xyz(
            maxShift * random.NextDoubleNeg1ToPos1(),
            maxShift * random.NextDoubleNeg1ToPos1(),
            maxShift * random.NextDoubleNeg1ToPos1());
        var rotation = Q.FromAxisAngle(RandomUnitAxis(random), maxRotation * random.NextDoubleNeg1ToPos1());

        return new Transform(shift, rotation);
    }

    static Vector3 RandomUnitAxis(Random random)
    {
        // Rejecting draws outside the unit ball, or too near its centre to normalize, makes the direction uniform.
        while (true)
        {
            var candidate = new Vector3(
                (float)random.NextDoubleNeg1ToPos1(),
                (float)random.NextDoubleNeg1ToPos1(),
                (float)random.NextDoubleNeg1ToPos1());
            var length = candidate.Length();

            if (length is > 1e-3f and <= 1f)
                return candidate / length;
        }
    }
}
