using Mayday.Domain;
using Mayday.Domain.MotionPlanning;
using Mayday.Domain.MotionPlanning.Internal.Gait;
using RobotDomain.Geometry;
using UnitsNet;

namespace MaydayTests.Unit.Domain.MotionPlanning.Internal.Gait.Base;

/// <summary>
/// A fake reach: every leg reaches a box in its own frame, from 0.06 m to 0.28 m out, 0.12 m to either side and
/// from 0.15 m below the mount up to it; at <see cref="StanceWidth"/> and <see cref="StandingLean"/> the footprints
/// stand about 0.16 m out and 0.08 m below. Its postures turn the coxa and tibia one revolution per metre the tip moves sideways
/// and up, so a swing turns them in proportion to its speed.
/// </summary>
sealed class GaitReach : LegReach
{
    /// <summary>The stance width the box is laid out around, fixed so the robot's default does not move the feet.</summary>
    public static readonly Length StanceWidth = Length.FromMeters(0.2675);

    /// <summary>The lean the box is laid out around: level, the ground 0.08 m below the thorax.</summary>
    public static readonly Transform StandingLean = Transform.FromXyz(new Xyz(0, 0, 0.08));

    /// <summary>
    /// The stance widths the box holds the feet at with room to step: 0.8 to 1.15 times <see cref="StanceWidth"/>,
    /// fixed so the robot's default range does not move the feet.
    /// </summary>
    public static readonly (Length Min, Length Max) StanceWidthRange = (StanceWidth * 0.8, StanceWidth * 1.15);

    /// <summary>The low body height, below <see cref="StandingLean"/>'s, fixed like the widths.</summary>
    public static readonly Length LowBodyHeight = Length.FromMeters(0.06);

    /// <summary>Between <see cref="LowBodyHeight"/> and <see cref="StandingLean"/>'s height.</summary>
    public static readonly Length LowWalkingHeight = Length.FromMeters(0.07);

    /// <summary>The least stance width of a low body, a step wider than <see cref="StanceWidth"/>.</summary>
    public static readonly Length LowStanceWidth = StanceWidth * 1.1;

    /// <summary>
    /// The robot's default walking parameters, but with <see cref="StanceWidthRange"/>, <see cref="LowBodyHeight"/>,
    /// <see cref="LowStanceWidth"/> and <see cref="LowWalkingHeight"/>.
    /// </summary>
    public static readonly WalkingParameters Parameters = WithStabilityMargin(WalkingParameters.Default.StabilityMargin);

    /// <summary>The regions of this reach, built once.</summary>
    public static readonly LegRegions Regions = LegRegions.Build(new GaitReach());

    /// <summary><see cref="Parameters"/> with the given stability margin.</summary>
    public static WalkingParameters WithStabilityMargin(Length margin) =>
        With(margin, WalkingParameters.Default.MaxStepLength);

    /// <summary><see cref="Parameters"/> with the given longest step.</summary>
    public static WalkingParameters WithMaxStepLength(Length maxStepLength) =>
        With(WalkingParameters.Default.StabilityMargin, maxStepLength);

    static WalkingParameters With(Length margin, Length maxStepLength)
    {
        var d = WalkingParameters.Default;
        return new WalkingParameters(
            StanceWidthRange, LowBodyHeight, LowStanceWidth, LowWalkingHeight, d.LiftHeight, d.VHalf, d.MinimumStep, maxStepLength, d.SettleTolerance, d.SwingToDriftRatio,
            d.SettleSpeed, d.MinSwingDuration, d.MaxSwingDuration, d.MaxLegsInAir, margin, d.CenterOfMassOffset,
            d.SoftRegionMargin, d.AverageLinearAcceleration, d.AverageAngularAcceleration, d.MinRampDuration,
            d.MaxSpeed, d.MaxTurnRate, d.LeanShiftRate, d.LeanRotationRate, d.JointSpeedHeadroom);
    }

    public bool Covers(MaydayLegId legId, Xyz legFrameTip) =>
        legFrameTip.X.Meters is >= 0.06 and <= 0.28
        && Math.Abs(legFrameTip.Y.Meters) <= 0.12
        && legFrameTip.Z.Meters is >= -0.15 and <= 0.0;

    public MaydayLegPosture PostureFor(MaydayLegId legId, Xyz legFrameTip, MaydayLegPosture startingPosture) =>
        MaydayLegPosture.FromRevolutions(legFrameTip.Y.Meters, 0, legFrameTip.Z.Meters);
}
