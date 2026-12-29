using System.Numerics;
using Generic;
using Mayday.Domain.MotionPlanning;
using RobotDomain.Geometry;
using UnitsNet;

namespace Mayday.Behaviors.Internal;

/// <summary>
/// How the sway behavior picks its next goal: a random lean anywhere within a reach budget, a random body pose near
/// where the sway started, a random stance width near the default, and the twist that walks the body toward its pose.
/// </summary>
public static class SwayStep
{
    /// <summary>The farthest a sway body pose lies from where the sway started, along the ground.</summary>
    public static readonly Length MaxBodyShift = Length.FromCentimeters(3);

    /// <summary>The farthest a sway body pose is turned from where the sway started.</summary>
    public static readonly Angle MaxBodyTurn = Angle.FromRevolutions(0.02);

    /// <summary>The largest share of <see cref="Stance.DefaultStanceRadius"/> a sway stance width differs by.</summary>
    public const double MaxStanceWidthShare = 0.05;

    /// <summary>The fastest the sway walks the body: a slight twist, well below the planner's cap.</summary>
    public static readonly Speed MaxSpeed = Speed.FromCentimetersPerSecond(2);

    /// <summary>The fastest the sway turns the body.</summary>
    public static readonly RotationalSpeed MaxTurnRate = RotationalSpeed.FromRevolutionsPerSecond(0.01);

    /// <summary>
    /// How fast the twist closes the gap to the body pose: the gap divided by this time, before the speed caps.
    /// </summary>
    public static readonly TimeSpan BodyTimeConstant = TimeSpan.FromSeconds(1);

    /// <summary>
    /// A random lean within <paramref name="budget"/>, drawn from <paramref name="random"/>: uniform over all leans
    /// whose shares of its <see cref="ReachBudget.MaxShift"/> and <see cref="ReachBudget.MaxRotation"/> add up to at most
    /// one, so most lie near that edge and none goes down to a sitting height. Its rotation is unit length. The same seed gives the same targets.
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

    /// <summary>
    /// A random body pose on the ground, relative to where the sway started, drawn from <paramref name="random"/>: a
    /// shift along the ground and a turn about the vertical, uniform over all poses whose shift's share of
    /// <see cref="MaxBodyShift"/> and turn's share of <see cref="MaxBodyTurn"/> add up to at most one, so most lie
    /// near that edge. Its height, roll and pitch are zero. The same seed gives the same poses.
    /// </summary>
    public static Transform RandomBodyPose(Random random)
    {
        // As for the lean: a point in three dimensions (two of shift, one of turn), kept when within the range.
        while (true)
        {
            var x = random.NextDoubleNeg1ToPos1();
            var y = random.NextDoubleNeg1ToPos1();
            var turn = random.NextDoubleNeg1ToPos1();

            if (Math.Sqrt(x * x + y * y) + Math.Abs(turn) <= 1)
                return new Transform(
                    new Xyz(MaxBodyShift * x, MaxBodyShift * y, Length.Zero),
                    Q.FromRpy(new Rpy(Angle.Zero, Angle.Zero, MaxBodyTurn * turn)));
        }
    }

    /// <summary>
    /// A random stance width drawn from <paramref name="random"/>, uniform within <see cref="MaxStanceWidthShare"/>
    /// of <see cref="Stance.DefaultStanceRadius"/> either way. The same seed gives the same widths.
    /// </summary>
    public static Length RandomStanceRadius(Random random) =>
        Stance.DefaultStanceRadius * (1 + MaxStanceWidthShare * random.NextDoubleNeg1ToPos1());

    /// <summary>
    /// The twist that walks a body at <paramref name="pose"/> toward <paramref name="target"/>, both on the ground
    /// relative to where the sway started: in the body's own frame, the gap's shift and turn divided by
    /// <see cref="BodyTimeConstant"/>, scaled down as a whole, keeping its direction, so it walks no faster than
    /// <see cref="MaxSpeed"/> and turns no faster than <see cref="MaxTurnRate"/>. Zero at the target, it shrinks as
    /// the body nears it, so the body comes to rest there. Its z, roll and pitch are zero.
    /// </summary>
    public static Twist TwistToward(Transform pose, Transform target)
    {
        var gap = target - pose;
        var timeConstant = Duration.FromSeconds(BodyTimeConstant.TotalSeconds);
        var vx = gap.Xyz.X / timeConstant;
        var vy = gap.Xyz.Y / timeConstant;
        var turnRate = TurnOf(gap) / timeConstant;

        var speed = Speed.FromMetersPerSecond(Math.Sqrt(Math.Pow(vx.MetersPerSecond, 2) + Math.Pow(vy.MetersPerSecond, 2)));
        var scale = Math.Min(
            1,
            Math.Min(
                speed > Speed.Zero ? MaxSpeed / speed : 1,
                turnRate.Abs() > RotationalSpeed.Zero ? MaxTurnRate / turnRate.Abs() : 1));

        return new Twist(
            new XyzSpeed(vx * scale, vy * scale, Speed.Zero),
            new RpySpeed(RotationalSpeed.Zero, RotationalSpeed.Zero, turnRate * scale));
    }

    /// <summary>
    /// The signed turn about the vertical of a pose on the ground, which turns about the vertical only: positive to
    /// the left, from -0.5 to 0.5 rev.
    /// </summary>
    public static Angle TurnOf(Transform pose)
    {
        var yaw = 2 * Math.Atan2(pose.Q.Z, pose.Q.W);
        return Angle.FromRadians(Math.IEEERemainder(yaw, 2 * Math.PI));
    }

    static Vector3 RandomPointInCube(Random random) =>
        new(
            (float)random.NextDoubleNeg1ToPos1(),
            (float)random.NextDoubleNeg1ToPos1(),
            (float)random.NextDoubleNeg1ToPos1());
}
