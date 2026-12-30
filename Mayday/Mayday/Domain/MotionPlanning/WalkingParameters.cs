using RobotDomain.Geometry;
using UnitsNet;

namespace Mayday.Domain.MotionPlanning;

/// <summary>
/// How Mayday walks: step sizes, swing timing, margins and rates, validated as a whole at construction.
/// <see cref="Default"/> holds the values Mayday walks with.
/// </summary>
/// <remarks>
/// The properties have no setters, so a <c>with</c> expression cannot change a value past the validation: build a
/// variation with the constructor.
/// </remarks>
public sealed record WalkingParameters
{
    /// <summary>The parameters Mayday walks with.</summary>
    public static readonly WalkingParameters Default = new(
        // The widths, measured by StepRoomTests every 0.005 m from 0.19 m to 0.34 m, where every leg has room for the
        // minimum step around its footprint on the 1/128 m posture map at the standing lean: 0.21 m to 0.315 m. The
        // least room is the front and back legs' 0.0375 m at 0.21 m and the centre legs' 0.0395 m at 0.315 m, against
        // the 0.0356 m needed; at 0.205 m the front and back legs, and at 0.32 m the centre legs, have too little
        // (knowledge/findings/leg-step-room.md). Lengths, not shares of the default width: the coverage's edges stand
        // still in the thorax frame when the default width changes.
        stanceWidthRange: (Length.FromMeters(0.21), Length.FromMeters(0.315)),
        // On the default posture map a foot swings to a 0.215 m footprint inside its hard region with the body from
        // 0.085 m up, and stands there from 0.055 m up; at 0.25 m it stands in it at every height down to 0.025 m, from
        // 0.245 m wide, and the robot has been raised at that width (MAY-169). Goals within the reach budget's ball
        // around standing stay above 0.104 m, so walking and swaying never count as low.
        lowBodyHeight: Length.FromMeters(0.09),
        lowStanceWidth: Length.FromMeters(0.25),
        // Walking at the default 0.215 m stance on echo, some direction gets stuck at a body height of 0.1 m or less, a
        // foot having drifted to where no swing out of it stays in its hard region; at 0.102 m and up none does.
        lowWalkingHeight: Length.FromMeters(0.105),
        // Higher than the lowest, as the links and servos give and the feet dragged at 0.03 m on the robot.
        liftHeight: Length.FromMeters(0.045),
        vHalf: Speed.FromCentimetersPerSecond(3),
        minimumStep: Length.FromCentimeters(2),
        maxStepLength: Length.FromCentimeters(8),
        settleTolerance: Length.FromCentimeters(1),
        swingToDriftRatio: 5,
        settleSpeed: Speed.FromMetersPerSecond(0.2),
        minSwingDuration: TimeSpan.FromSeconds(0.3),
        maxSwingDuration: TimeSpan.FromSeconds(0.8),
        maxLegsInAir: 2,
        stabilityMargin: Length.FromCentimeters(3),
        centerOfMassOffset: Xyz.Zero,
        softRegionMargin: Length.FromCentimeters(1),
        averageLinearAcceleration: Acceleration.FromCentimetersPerSecondSquared(20),
        averageAngularAcceleration: RotationalAcceleration.FromRevolutionsPerSecondSquared(0.2),
        minRampDuration: TimeSpan.FromSeconds(0.3),
        // About what the gait sustains, measured on echo with the 1/128 m map and the 1 rev/s joint speed limit
        // (MAY-164): commanded 0.08 m/s, 0.073 m/s forward and 0.068 m/s sideways at the 0.25 m stance, 0.044 and
        // 0.035 m/s at 0.215 m; commanded 0.05 rev/s, all of it at 0.25 m and 0.046 rev/s at 0.215 m. The owner drove it
        // on the robot, to almost 0.08 m/s at a wide stance.
        maxSpeed: Speed.FromMetersPerSecond(0.08),
        maxTurnRate: RotationalSpeed.FromRevolutionsPerSecond(0.05),
        leanShiftRate: Speed.FromCentimetersPerSecond(2),
        leanRotationRate: RotationalSpeed.FromRevolutionsPerSecond(0.05),
        jointSpeedHeadroom: Ratio.FromPercent(80));

    /// <summary>The least a swinging foot rises.</summary>
    // Three times the posture map's accuracy of about 0.01 m (knowledge/findings/posture-map-accuracy.md), so a swing
    // clears the ground by more than the map can misplace the foot.
    public static readonly Length LowestLiftHeight = Length.FromCentimeters(3);

    /// <summary>Checks every value and builds the parameters.</summary>
    /// <exception cref="ArgumentOutOfRangeException">
    /// A <paramref name="stanceWidthRange"/> whose least width is zero or less or above its greatest, or without
    /// <paramref name="lowStanceWidth"/> in it; a <paramref name="lowWalkingHeight"/> below
    /// <paramref name="lowBodyHeight"/>; a length, speed, acceleration, rate or duration of zero or less; <paramref name="liftHeight"/> below 3 cm;
    /// <paramref name="maxLegsInAir"/> outside 1 to 3; <paramref name="jointSpeedHeadroom"/> of 0% or less, or above
    /// 100%; <paramref name="minSwingDuration"/> above <paramref name="maxSwingDuration"/>; or
    /// <paramref name="swingToDriftRatio"/> of at most 6 / <paramref name="maxLegsInAir"/> − 1.
    /// </exception>
    public WalkingParameters(
        (Length Min, Length Max) stanceWidthRange,
        Length lowBodyHeight,
        Length lowStanceWidth,
        Length lowWalkingHeight,
        Length liftHeight,
        Speed vHalf,
        Length minimumStep,
        Length maxStepLength,
        Length settleTolerance,
        double swingToDriftRatio,
        Speed settleSpeed,
        TimeSpan minSwingDuration,
        TimeSpan maxSwingDuration,
        int maxLegsInAir,
        Length stabilityMargin,
        Xyz centerOfMassOffset,
        Length softRegionMargin,
        Acceleration averageLinearAcceleration,
        RotationalAcceleration averageAngularAcceleration,
        TimeSpan minRampDuration,
        Speed maxSpeed,
        RotationalSpeed maxTurnRate,
        Speed leanShiftRate,
        RotationalSpeed leanRotationRate,
        Ratio jointSpeedHeadroom)
    {
        RequirePositive(lowBodyHeight.Meters, nameof(lowBodyHeight));
        RequirePositive(vHalf.MetersPerSecond, nameof(vHalf));
        RequirePositive(minimumStep.Meters, nameof(minimumStep));
        RequirePositive(maxStepLength.Meters, nameof(maxStepLength));
        RequirePositive(settleTolerance.Meters, nameof(settleTolerance));
        RequirePositive(settleSpeed.MetersPerSecond, nameof(settleSpeed));
        RequirePositive(minSwingDuration.TotalSeconds, nameof(minSwingDuration));
        RequirePositive(maxSwingDuration.TotalSeconds, nameof(maxSwingDuration));
        RequirePositive(stabilityMargin.Meters, nameof(stabilityMargin));
        RequirePositive(softRegionMargin.Meters, nameof(softRegionMargin));
        RequirePositive(averageLinearAcceleration.MetersPerSecondSquared, nameof(averageLinearAcceleration));
        RequirePositive(averageAngularAcceleration.RadiansPerSecondSquared, nameof(averageAngularAcceleration));
        RequirePositive(minRampDuration.TotalSeconds, nameof(minRampDuration));
        RequirePositive(maxSpeed.MetersPerSecond, nameof(maxSpeed));
        RequirePositive(maxTurnRate.RadiansPerSecond, nameof(maxTurnRate));
        RequirePositive(leanShiftRate.MetersPerSecond, nameof(leanShiftRate));
        RequirePositive(leanRotationRate.RadiansPerSecond, nameof(leanRotationRate));

        if (stanceWidthRange.Min <= Length.Zero || stanceWidthRange.Min > stanceWidthRange.Max)
            throw new ArgumentOutOfRangeException(
                nameof(stanceWidthRange), stanceWidthRange, "Must be above zero, the least width first.");
        if (lowStanceWidth < stanceWidthRange.Min || lowStanceWidth > stanceWidthRange.Max)
            throw new ArgumentOutOfRangeException(
                nameof(lowStanceWidth), lowStanceWidth, $"Must lie in {nameof(stanceWidthRange)}.");
        if (lowWalkingHeight < lowBodyHeight)
            throw new ArgumentOutOfRangeException(
                nameof(lowWalkingHeight), lowWalkingHeight, $"Must not be below {nameof(lowBodyHeight)}.");
        if (liftHeight < LowestLiftHeight)
            throw new ArgumentOutOfRangeException(
                nameof(liftHeight), liftHeight, $"Must be at least {LowestLiftHeight.Centimeters} cm.");
        if (maxLegsInAir is < 1 or > 3)
            throw new ArgumentOutOfRangeException(nameof(maxLegsInAir), maxLegsInAir, "Must be 1 to 3.");
        if (jointSpeedHeadroom.DecimalFractions is <= 0 or > 1)
            throw new ArgumentOutOfRangeException(
                nameof(jointSpeedHeadroom), jointSpeedHeadroom, "Must be above 0% and at most 100%.");
        if (minSwingDuration > maxSwingDuration)
            throw new ArgumentOutOfRangeException(
                nameof(minSwingDuration), minSwingDuration, $"Must not exceed {nameof(maxSwingDuration)}.");

        // With swings ratio times faster than the drift, a leg spends 1 / (ratio + 1) of its cycle in the air, so six
        // legs keep at most maxLegsInAir in the air only when 6 / (ratio + 1) < maxLegsInAir. Necessary, not
        // sufficient: swings clamped longer than nominal lower the capacity further.
        var lowestRatio = 6.0 / maxLegsInAir - 1;
        if (swingToDriftRatio <= lowestRatio)
            throw new ArgumentOutOfRangeException(
                nameof(swingToDriftRatio),
                swingToDriftRatio,
                $"Must be above {lowestRatio} for {maxLegsInAir} legs in the air.");

        StanceWidthRange = stanceWidthRange;
        LowBodyHeight = lowBodyHeight;
        LowStanceWidth = lowStanceWidth;
        LowWalkingHeight = lowWalkingHeight;
        LiftHeight = liftHeight;
        VHalf = vHalf;
        MinimumStep = minimumStep;
        MaxStepLength = maxStepLength;
        SettleTolerance = settleTolerance;
        SwingToDriftRatio = swingToDriftRatio;
        SettleSpeed = settleSpeed;
        MinSwingDuration = minSwingDuration;
        MaxSwingDuration = maxSwingDuration;
        MaxLegsInAir = maxLegsInAir;
        StabilityMargin = stabilityMargin;
        CenterOfMassOffset = centerOfMassOffset;
        SoftRegionMargin = softRegionMargin;
        AverageLinearAcceleration = averageLinearAcceleration;
        AverageAngularAcceleration = averageAngularAcceleration;
        MinRampDuration = minRampDuration;
        MaxSpeed = maxSpeed;
        MaxTurnRate = maxTurnRate;
        LeanShiftRate = leanShiftRate;
        LeanRotationRate = leanRotationRate;
        JointSpeedHeadroom = jointSpeedHeadroom;
    }

    /// <summary>
    /// The least and the greatest stance width, the mean distance of the footprints from the thorax origin, that the
    /// planner walks with: a goal's width outside it is clamped to it.
    /// </summary>
    public (Length Min, Length Max) StanceWidthRange { get; }

    /// <summary>
    /// The height of the thorax over the ground below which the body is low: the feet then stand at least
    /// <see cref="LowStanceWidth"/> wide, and the body does not walk.
    /// </summary>
    public Length LowBodyHeight { get; }

    /// <summary>
    /// The least stance width while the body is low: wide enough that every foot reaches the ground however low the body
    /// may go. Also the least while walking below <see cref="LowWalkingHeight"/>.
    /// </summary>
    public Length LowStanceWidth { get; }

    /// <summary>
    /// The height of the thorax over the ground below which the feet stand at least <see cref="LowStanceWidth"/> wide to
    /// walk: nearer the body, a foot can drift to where it has no room to lift.
    /// </summary>
    public Length LowWalkingHeight { get; }

    /// <summary>The height a swinging foot peaks at, above the ground.</summary>
    public Length LiftHeight { get; }

    /// <summary>The drift speed at which the step length is half the longest step the leg has room for.</summary>
    public Speed VHalf { get; }

    /// <summary>The shortest step a drifting leg takes.</summary>
    public Length MinimumStep { get; }

    /// <summary>The cap on the longest step a leg takes, whatever its room.</summary>
    public Length MaxStepLength { get; }

    /// <summary>How far from its landing point a foot may stay without stepping there.</summary>
    public Length SettleTolerance { get; }

    /// <summary>How many times faster than its drift a foot swings.</summary>
    public double SwingToDriftRatio { get; }

    /// <summary>The slowest a foot swings: the speed of steps at little or no drift.</summary>
    public Speed SettleSpeed { get; }

    /// <summary>The shortest nominal swing.</summary>
    public TimeSpan MinSwingDuration { get; }

    /// <summary>The longest swing.</summary>
    public TimeSpan MaxSwingDuration { get; }

    /// <summary>How many legs may swing at once.</summary>
    public int MaxLegsInAir { get; }

    /// <summary>How far inside the support area the centre of mass must stay when a leg lifts.</summary>
    public Length StabilityMargin { get; }

    /// <summary>The centre of mass, seen from the thorax origin.</summary>
    public Xyz CenterOfMassOffset { get; }

    /// <summary>How far inside its hard region a point must be to lie in the soft region.</summary>
    public Length SoftRegionMargin { get; }

    /// <summary>The average acceleration of a change of the walking speed.</summary>
    public Acceleration AverageLinearAcceleration { get; }

    /// <summary>The average acceleration of a change of the turning speed.</summary>
    public RotationalAcceleration AverageAngularAcceleration { get; }

    /// <summary>The shortest change of the twist.</summary>
    public TimeSpan MinRampDuration { get; }

    /// <summary>The fastest the body walks: the goal's twist is scaled down to it, with its turn.</summary>
    public Speed MaxSpeed { get; }

    /// <summary>The fastest the body turns: the goal's twist is scaled down to it, with its walking speed.</summary>
    public RotationalSpeed MaxTurnRate { get; }

    /// <summary>The fastest the lean shifts.</summary>
    public Speed LeanShiftRate { get; }

    /// <summary>The fastest the lean rotates.</summary>
    public RotationalSpeed LeanRotationRate { get; }

    /// <summary>The share of the joint speed limit a planned swing may use.</summary>
    public Ratio JointSpeedHeadroom { get; }

    static void RequirePositive(double value, string name)
    {
        if (value <= 0)
            throw new ArgumentOutOfRangeException(name, value, "Must be above zero.");
    }
}
