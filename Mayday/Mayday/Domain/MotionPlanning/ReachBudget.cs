using RobotDomain.Geometry;
using UnitsNet;

namespace Mayday.Domain.MotionPlanning;

/// <summary>
/// How far the thorax may lean from standing still while every leg can still reach its footprint. A lean's rotation
/// angle and its shift from <see cref="Center"/> share one budget: their shares of <see cref="MaxRotation"/> and
/// <see cref="MaxShift"/> may add up to at most one. Straight below that, down to <see cref="LowestHeight"/>, the thorax
/// may sink but only upright and centred, as it does to sit down.
/// </summary>
public record ReachBudget
{
    /// <param name="maxRotation">R0: the largest rotation angle, with no shift. Must be positive.</param>
    /// <param name="maxShift">T0: the largest shift from <paramref name="center"/>, with no rotation. Must be positive.</param>
    /// <param name="center">The lean position the shift is measured from.</param>
    /// <param name="lowestHeight">
    /// The lowest an upright, centred thorax may go; none to go no lower than <paramref name="maxShift"/> below
    /// <paramref name="center"/>.
    /// </param>
    /// <exception cref="ArgumentOutOfRangeException">
    /// When a limit is zero or negative, or the lowest height lies above the lowest the shift allows.
    /// </exception>
    public ReachBudget(Angle maxRotation, Length maxShift, Xyz center, Length? lowestHeight = null)
    {
        if (maxRotation <= Angle.Zero)
            throw new ArgumentOutOfRangeException(nameof(maxRotation), maxRotation, "Must be positive.");
        if (maxShift <= Length.Zero)
            throw new ArgumentOutOfRangeException(nameof(maxShift), maxShift, "Must be positive.");

        if (lowestHeight > center.Z - maxShift)
            throw new ArgumentOutOfRangeException(
                nameof(lowestHeight), lowestHeight, $"Must not exceed the centre's height less {nameof(maxShift)}.");

        MaxRotation = maxRotation;
        MaxShift = maxShift;
        Center = center;
        LowestHeight = lowestHeight ?? center.Z - maxShift;
    }

    /// <summary>
    /// The budget measured for Mayday's default posture map, centred on <see cref="Motion.StandingStill"/>'s lean
    /// at its stance width: within it, every leg's tip stays in its hard region of the map. Below
    /// <see cref="WalkingParameters.LowBodyHeight"/> that takes the stance the planner widens to there. Its lowest height
    /// is <see cref="Motion.Sitting"/>'s.
    /// </summary>
    // Measured 2026-12-20 on echo with the default posture map (1/128 m cells, 1/384 rev joint steps), by
    // ReachSweepTests in MaydayTests: scans outward along 26 rotation axes and 26 shift directions (the directions to
    // the cells around the centre of a 3×3×3 grid), in steps of 0.0003 rev and 0.5 mm, to the first lean, rotation or
    // shift alone, that puts some leg's tip outside its LegRegions hard region. Footprints at the 0.215 m default
    // stance, the thorax 0.12 m up (MAY-167). Smallest rotation: 0.0360 rev, about (±1, ±1, 0)/√2. Smallest shift:
    // 0.032 m, along (±1, ±1, 0)/√2. Each less 1/64 m, above the map's lookup error (or 0.0101 rev at the farthest
    // tip), rounded down. No shrink factor was needed for the hard-region test inside the budget.
    public static ReachBudget Measured { get; } = new(
        maxRotation: Angle.FromRevolutions(0.025),
        maxShift: Length.FromMeters(0.016),
        center: Motion.StandingStill.Lean.Xyz,
        lowestHeight: Motion.Sitting.Lean.Xyz.Z);

    /// <summary>R0: the largest rotation angle of a lean with no shift.</summary>
    public Angle MaxRotation { get; }

    /// <summary>T0: the largest shift from <see cref="Center"/> of a lean with no rotation.</summary>
    public Length MaxShift { get; }

    /// <summary>The lean position shifts are measured from.</summary>
    public Xyz Center { get; }

    /// <summary>The lowest an upright, centred thorax may go.</summary>
    public Length LowestHeight { get; }

    /// <summary>
    /// The share of the budget the lean uses: its rotation angle over <see cref="MaxRotation"/> plus its distance
    /// from <see cref="Center"/> over <see cref="MaxShift"/>. At most 1 is within budget. Of a lean more than
    /// <see cref="MaxShift"/> below the centre: 1, plus the shares of its rotation, of its distance to the side of the
    /// centre and of its depth below <see cref="LowestHeight"/>.
    /// </summary>
    public double Of(Transform lean)
    {
        if (!IsBelowTheShifts(lean))
            return lean.Q.Angle / MaxRotation + (lean.Xyz - Center).Length / MaxShift;

        var sideways = (lean.Xyz - Center) with { Z = Length.Zero };
        var tooDeep = UnitMath.Max(LowestHeight - lean.Xyz.Z, Length.Zero);
        return 1 + lean.Q.Angle / MaxRotation + (sideways.Length + tooDeep) / MaxShift;
    }

    bool IsBelowTheShifts(Transform lean) =>
        LowestHeight < Center.Z - MaxShift && lean.Xyz.Z < Center.Z - MaxShift;

    // Leans at the edge of the budget, for example a goal already clamped and set again, must not be scaled again
    // by rounding error. Q builds rotations in float precision, which puts a rotation's share of the budget off by
    // up to about 1e-6.
    const double Tolerance = 1e-5;

    /// <summary>
    /// The motion with its lean scaled into the budget. A motion within budget is returned as the same instance.
    /// One over budget gets its rotation angle and its shift from <see cref="Center"/> both scaled by one over its
    /// budget, keeping the rotation axis, the shift direction, the twist and the stance radius, so it uses exactly
    /// the whole budget; one more than <see cref="MaxShift"/> below the centre is instead made upright and centred at its
    /// height, or at <see cref="LowestHeight"/> if that is higher.
    /// </summary>
    public ReachClamp Clamp(Motion motion)
    {
        var budget = Of(motion.Lean);

        if (budget <= 1.0 + Tolerance)
            return new(motion, budget, WasClamped: false);

        if (IsBelowTheShifts(motion.Lean))
        {
            var upright = Transform.FromXyz(Center with { Z = UnitMath.Max(motion.Lean.Xyz.Z, LowestHeight) });
            return new(motion with { Lean = upright }, budget, WasClamped: true);
        }

        var factor = 1.0 / budget;

        // Q * factor scales the angle of the shorter rotation about its own axis.
        var clampedLean = new Transform(
            Center + (motion.Lean.Xyz - Center) * factor,
            motion.Lean.Q * factor);

        return new(motion with { Lean = clampedLean }, budget, WasClamped: true);
    }
}

/// <param name="Motion">The motion, scaled into the budget when needed.</param>
/// <param name="Budget">The share of the budget the requested motion's lean used, before any scaling.</param>
/// <param name="WasClamped">Whether the lean was over budget and scaled down.</param>
public record ReachClamp(Motion Motion, double Budget, bool WasClamped);
