using LanguageExt;
using Mayday.Domain.MotionPlanning;
using RobotDomain.Geometry;
using UnitsNet;
using Length = UnitsNet.Length;

namespace Mayday.Behaviors.Internal;

/// <summary>
/// How key presses change the motion Mayday is driven at: each press moves one part of it one step, and the motion keeps
/// it until another press changes it. The result stays within the walking parameters and the reach budget.
/// </summary>
public static class KeyboardMotion
{
    /// <summary>How much one press changes the walking speed.</summary>
    public static readonly Speed SpeedStep = Speed.FromMetersPerSecond(0.01);

    /// <summary>How much one press changes the turning speed.</summary>
    public static readonly RotationalSpeed TurnStep = RotationalSpeed.FromRevolutionsPerSecond(0.01);

    /// <summary>How much one press raises or lowers the body.</summary>
    public static readonly Length HeightStep = Length.FromMeters(0.01);

    /// <summary>How far one press shifts the body over its feet.</summary>
    public static readonly Length ShiftStep = Length.FromMeters(0.004);

    /// <summary>How far one press tilts or twists the body.</summary>
    public static readonly Angle TiltStep = Angle.FromRevolutions(0.005);

    /// <summary>How much one press changes the stance width.</summary>
    public static readonly Length StanceStep = Length.FromMeters(0.01);

    static readonly WalkingParameters Limits = WalkingParameters.Default;

    // Just inside the measured budget: a small rotation scaled in float precision misses its angle by up to about
    // 0.0001 rev, and a goal at the very edge would then be clamped, and logged, by the planner at every renewal.
    static readonly ReachBudget Reach = new(
        ReachBudget.Measured.MaxRotation * 0.98,
        ReachBudget.Measured.MaxShift * 0.98,
        ReachBudget.Measured.Center,
        ReachBudget.Measured.LowestHeight);

    /// <summary>Every key that changes the motion.</summary>
    public static IReadOnlyList<KeyBinding> Bindings { get; } =
    [
        new(ConsoleKey.W, "forward", m => WalkForward(m, 1)),
        new(ConsoleKey.S, "back", m => WalkForward(m, -1)),
        new(ConsoleKey.Q, "left", m => WalkLeft(m, 1)),
        new(ConsoleKey.E, "right", m => WalkLeft(m, -1)),
        new(ConsoleKey.A, "turn L", m => TurnLeft(m, 1)),
        new(ConsoleKey.D, "turn R", m => TurnLeft(m, -1)),
        new(ConsoleKey.Spacebar, "stop", m => m with { Twist = Twist.Zero }),
        new(ConsoleKey.R, "raise", m => Shift(m, new Xyz(Length.Zero, Length.Zero, HeightStep))),
        new(ConsoleKey.F, "lower", m => Shift(m, new Xyz(Length.Zero, Length.Zero, -HeightStep))),
        new(ConsoleKey.UpArrow, "shift", m => Shift(m, new Xyz(ShiftStep, Length.Zero, Length.Zero))),
        new(ConsoleKey.DownArrow, "shift", m => Shift(m, new Xyz(-ShiftStep, Length.Zero, Length.Zero))),
        new(ConsoleKey.LeftArrow, "shift", m => Shift(m, new Xyz(Length.Zero, ShiftStep, Length.Zero))),
        new(ConsoleKey.RightArrow, "shift", m => Shift(m, new Xyz(Length.Zero, -ShiftStep, Length.Zero))),
        new(ConsoleKey.I, "nose dn", m => Tilt(m, new Rpy(Angle.Zero, TiltStep, Angle.Zero))),
        new(ConsoleKey.K, "nose up", m => Tilt(m, new Rpy(Angle.Zero, -TiltStep, Angle.Zero))),
        new(ConsoleKey.J, "tilt L", m => Tilt(m, new Rpy(-TiltStep, Angle.Zero, Angle.Zero))),
        new(ConsoleKey.L, "tilt R", m => Tilt(m, new Rpy(TiltStep, Angle.Zero, Angle.Zero))),
        new(ConsoleKey.U, "twist L", m => Tilt(m, new Rpy(Angle.Zero, Angle.Zero, TiltStep))),
        new(ConsoleKey.O, "twist R", m => Tilt(m, new Rpy(Angle.Zero, Angle.Zero, -TiltStep))),
        new(ConsoleKey.X, "widen", m => m with { StanceRadius = m.StanceRadius + StanceStep }),
        new(ConsoleKey.Z, "narrow", m => m with { StanceRadius = m.StanceRadius - StanceStep }),
        new(ConsoleKey.C, "reset", m => Motion.StandingStill with { Twist = m.Twist }),
        new(ConsoleKey.G, "sit/up", m => IsLow(m) ? Motion.StandingStill : Motion.Sitting),
    ];

    /// <summary>
    /// The motion after <paramref name="key"/> is pressed while driven at <paramref name="motion"/>; none for a key
    /// without a binding. The walking speed, forward and sideways together, and the turn are kept within the fastest
    /// Mayday walks and turns: at full speed, a press toward another direction turns the walk that way. The stance width
    /// is kept within its range, and the lean just within <see cref="ReachBudget.Measured"/>, where a press past the edge
    /// takes a little from the lean's other parts. A body too low to walk gets no twist.
    /// </summary>
    public static Option<Motion> Press(ConsoleKey key, Motion motion) =>
        Bindings
            .Where(b => b.Key == key)
            .Select(b => WithinLimits(b.Change(motion)))
            .ToOption();

    static Motion WalkForward(Motion motion, int steps) =>
        motion with { Twist = motion.Twist with { Xyz = motion.Twist.Xyz with { X = Stepped(motion.Twist.Xyz.X, steps) } } };

    static Motion WalkLeft(Motion motion, int steps) =>
        motion with { Twist = motion.Twist with { Xyz = motion.Twist.Xyz with { Y = Stepped(motion.Twist.Xyz.Y, steps) } } };

    // Whole steps, so stepping up and back down again gives exactly zero, which the planner takes for standing still.
    static Speed Stepped(Speed speed, int steps) => SpeedStep * (Math.Round(speed / SpeedStep) + steps);

    static Motion TurnLeft(Motion motion, int steps)
    {
        var turn = TurnStep * (Math.Round(motion.Twist.Rpy.Y / TurnStep) + steps);
        return motion with { Twist = motion.Twist with { Rpy = motion.Twist.Rpy with { Y = turn } } };
    }

    static Motion Shift(Motion motion, Xyz shift) =>
        motion with { Lean = motion.Lean with { Xyz = motion.Lean.Xyz + shift } };

    // About the ground's axes, so a key tilts the same way however the body is twisted.
    static Motion Tilt(Motion motion, Rpy tilt) =>
        motion with { Lean = motion.Lean with { Q = Q.FromRpy(tilt) + motion.Lean.Q } };

    static Motion WithinLimits(Motion motion)
    {
        var inReach = Reach.Clamp(motion).Motion;
        return inReach with
        {
            Twist = IsLow(inReach) ? Twist.Zero : WithinLimits(inReach.Twist),
            StanceRadius = UnitMath.Clamp(
                inReach.StanceRadius, Limits.StanceWidthRange.Min, Limits.StanceWidthRange.Max),
        };
    }

    static Twist WithinLimits(Twist twist)
    {
        var speed = Speed.FromMetersPerSecond(
            double.Hypot(twist.Xyz.X.MetersPerSecond, twist.Xyz.Y.MetersPerSecond));
        var share = speed > Limits.MaxSpeed ? Limits.MaxSpeed / speed : 1.0;
        return new Twist(
            twist.Xyz with { X = twist.Xyz.X * share, Y = twist.Xyz.Y * share },
            twist.Rpy with { Y = UnitMath.Clamp(twist.Rpy.Y, -Limits.MaxTurnRate, Limits.MaxTurnRate) });
    }

    static bool IsLow(Motion motion) => motion.Lean.Xyz.Z < Limits.LowBodyHeight;
}
