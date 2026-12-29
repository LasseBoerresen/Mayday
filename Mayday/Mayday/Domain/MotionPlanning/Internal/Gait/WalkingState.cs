using RobotDomain.Geometry;

namespace Mayday.Domain.MotionPlanning.Internal.Gait;

/// <summary>
/// Everything the walking core carries from one tick to the next: per leg, a grounded foot or a swing, with the
/// leg's last commanded posture; the twist ramp; the applied lean; and the share of the commanded twist the body may
/// move at. Immutable.
/// </summary>
/// <param name="Legs">Each leg's state.</param>
/// <param name="Ramp">The twist ramp, whose twist is the body's achieved twist.</param>
/// <param name="AppliedLean">The lean sent on the last tick: the thorax's pose in the ground frame.</param>
/// <param name="BodySpeedFactor">
/// The share of the commanded twist, from 0 to 1, the next tick ramps toward, as the last tick's feet allowed.
/// </param>
public sealed record WalkingState(
    MaydayStructureSet<LegState> Legs, TwistRamp Ramp, Transform AppliedLean, double BodySpeedFactor)
{
    /// <summary>
    /// Every foot grounded at its ground-frame position, with its leg's last commanded posture; the ramp at rest at
    /// zero twist; the given lean applied; a body-speed factor of zero, so the first tick ramps toward no twist while
    /// it works out how far the feet allow.
    /// </summary>
    public static WalkingState AllGrounded(
        MaydayStructureSet<Xyz> groundPositions, MaydayStructureSet<MaydayLegPosture> postures, Transform lean) =>
        new(
            groundPositions.CombineWith(postures, LegState (p, posture) => new GroundedLeg(p, posture)),
            TwistRamp.AtRest,
            lean,
            BodySpeedFactor: 0);

    /// <summary>This state with the leg <paramref name="legId"/> replaced by <paramref name="leg"/>.</summary>
    public WalkingState WithLeg(MaydayLegId legId, LegState leg)
    {
        var legs = Legs.ToLegDict();
        legs[legId] = leg;
        return this with { Legs = MaydayStructureSet<LegState>.FromLegDict(legs) };
    }
}

/// <summary>One leg's state in the walk: its foot grounded or swinging, and the posture last commanded to it.</summary>
/// <param name="LastCommandedPosture">Where the leg's next posture lookup starts from.</param>
public abstract record LegState(MaydayLegPosture LastCommandedPosture);

/// <summary>
/// A foot on the ground, holding the robot up; or, before its first step, a foot held still in the air by a robot the
/// planner took over from sitting.
/// </summary>
/// <param name="Position">Where the foot is, in the ground frame.</param>
/// <param name="LastCommandedPosture">Where the leg's next posture lookup starts from.</param>
public sealed record GroundedLeg(Xyz Position, MaydayLegPosture LastCommandedPosture) : LegState(LastCommandedPosture);

/// <summary>A foot in the air, on its way to its landing point.</summary>
/// <param name="Swing">The foot's path, in the ground frame.</param>
/// <param name="SinceLift">How long ago the foot lifted.</param>
/// <param name="LastCommandedPosture">Where the leg's next posture lookup starts from.</param>
public sealed record SwingingLeg(SwingPath Swing, TimeSpan SinceLift, MaydayLegPosture LastCommandedPosture)
    : LegState(LastCommandedPosture)
{
    /// <summary>Where the foot is now, in the ground frame.</summary>
    public Xyz Position => Swing.PositionAt(SinceLift);

    /// <summary>The share of the swing done, from 0 to 1.</summary>
    public double Progress => Swing.ProgressAt(SinceLift);
}
