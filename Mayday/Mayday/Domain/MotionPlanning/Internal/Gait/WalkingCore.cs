using LanguageExt;
using Mayday.Domain.Components;
using RobotDomain.Geometry;
using UnitsNet;
using static LanguageExt.Prelude;
using static Mayday.Domain.MotionPlanning.MaydayPlannerStatus;
using Length = UnitsNet.Length;

namespace Mayday.Domain.MotionPlanning.Internal.Gait;

/// <summary>
/// How Mayday walks, one tick at a time: a pure function of the walking state, the goal and the tick's duration,
/// with no clock, scheduler or hardware. Each tick it ramps the body's twist toward the goal's, moves the grounded
/// feet with the ground, lifts a leg whose foot has drifted a whole step or is running out of room, moves swinging
/// feet along smooth paths, and emits where every tip should be.
/// </summary>
/// <remarks>
/// This version lifts one leg at a time, so five feet always hold the robot, and caps the twist so no foot drifts
/// faster than <see cref="FootDriftCap"/>, at which one leg at a time keeps up. It has no stability check and does
/// not slow the body when a foot runs short of room (MAY-121 design, Step 6). The lean moves only while every foot
/// stands within <see cref="WalkingParameters.SettleTolerance"/> of its footprint and the body is at rest.
/// </remarks>
public static class WalkingCore
{
    /// <summary>How many legs swing at once in this version: one, so five feet always hold the robot.</summary>
    public const int MaxLegsInAir = 1;

    /// <summary>
    /// The interval swings are checked at, before a lift: the planner's tick, at which their samples are commanded.
    /// </summary>
    public static readonly TimeSpan SampleInterval = TimeSpan.FromMilliseconds(50);

    // The tie-break in urgency, and the order of the legs around the body: from front-left, counter-clockwise seen
    // from above.
    static readonly MaydayLegId[] Ring =
    [
        MaydayLegId.LeftFront, MaydayLegId.LeftCenter, MaydayLegId.LeftBack,
        MaydayLegId.RightBack, MaydayLegId.RightCenter, MaydayLegId.RightFront,
    ];

    // A re-aim moves the landing point at least this far; nearer landing points are kept, so rounding does not
    // re-plan a swing every tick.
    static readonly Length LeastReAim = Length.FromMillimeters(0.1);

    /// <summary>
    /// The fastest any footprint may drift; the goal's twist is scaled down so that none drifts faster. At this
    /// speed a step is the 2 cm minimum and a stance lasts about 2 s, so one leg in the air at a time keeps up
    /// (MAY-121 design, Step 5c).
    /// </summary>
    public static readonly Speed FootDriftCap = Speed.FromCentimetersPerSecond(1);

    /// <summary>
    /// One tick of walking, <paramref name="dt"/> long: the state at its end, the thorax-frame tip targets for that
    /// moment, and what the tick did.
    /// </summary>
    /// <param name="state">The state at the start of the tick.</param>
    /// <param name="goal">
    /// What to walk toward. Without a goal the twist ramps to zero, swings in the air land, no leg lifts and the lean
    /// is held.
    /// </param>
    /// <param name="dt">How long the tick lasts.</param>
    /// <param name="parameters">How Mayday walks.</param>
    /// <param name="regions">Where each leg can put its foot.</param>
    /// <param name="reach">Which posture reaches a tip, for the joint speed check and each leg's commanded posture.</param>
    /// <param name="jointSpeedLimit">
    /// The fastest a joint may turn; swings are planned within <see cref="WalkingParameters.JointSpeedHeadroom"/> of it.
    /// </param>
    /// <remarks>
    /// A leg lifts when its foot is a whole step from its landing point, or at least
    /// <see cref="WalkingParameters.SettleTolerance"/> from it, or when its remaining travel is shorter than it drifts
    /// during one swing. Legs lift most urgent first: least remaining travel, then farthest from the landing point,
    /// then in ring order from the front-left. A leg lifts only while fewer than <see cref="MaxLegsInAir"/> legs swing,
    /// when its whole swing stays in its hard region, and when its swing, lengthened by ticks up to
    /// <see cref="WalkingParameters.MaxSwingDuration"/> as needed, turns no joint too fast.
    /// </remarks>
    public static WalkingTickResult Next(
        WalkingState state,
        Option<WalkingGoal> goal,
        TimeSpan dt,
        WalkingParameters parameters,
        LegRegions regions,
        LegReach reach,
        RotationalSpeed jointSpeedLimit)
    {
        var tick = new Tick(
            parameters, regions, new CountingLegReach(reach), jointSpeedLimit * parameters.JointSpeedHeadroom.DecimalFractions);

        // Stage 1: ramp the twist toward the goal's, capped so no footprint drifts too fast.
        var footprints = goal.Map(g => MaydayLegId.AllLegIds.ToDictionary(
            l => l, l => Stance.GetFootprintInGroundFrameFor(l, g.StanceWidth)));
        var target = goal.Map(g => Planar(g.Twist)).IfNone(Twist.Zero);
        var (cappedTarget, twistClamped) = footprints.Match(
            fp => CapFootDrift(target, fp.Values),
            () => (target, false));
        var ramp = state.Ramp.Next(cappedTarget, dt, parameters);
        var twist = ramp.Twist;

        // Grounded feet ride the ground; swinging feet move on along their paths and land at their ends.
        var legs = MaydayLegId.AllLegIds.ToDictionary(l => l, l => Advance(state.Legs[l], twist, dt));
        var lean = state.AppliedLean;
        var remaining = MaydayLegId.AllLegIds.ToDictionary(
            l => l,
            l => legs[l] is GroundedLeg g
                ? regions.RemainingTravel(l, g.Position, twist, lean, parameters)
                : Length.Zero);
        var blocked = MaydayLegId.AllLegIds.ToDictionary(l => l, _ => Block.None);

        footprints.IfSome(fp => StepLegs(legs, blocked, remaining, fp, twist, lean, tick));

        // The lean moves only while every foot stands at home and the body is at rest.
        var allHome = footprints.Match(
            fp => legs.All(l => l.Value is GroundedLeg g
                && HorizontalDistance(g.Position, fp[l.Key]) <= parameters.SettleTolerance),
            () => false);
        var appliedLean = goal
            .Filter(_ => allHome && ramp.IsAtRest)
            .Match(g => LeanStep(lean, g.Lean, g.LeanArrivesIn, dt, parameters), () => lean);

        var (targets, outside) = Emit(legs, appliedLean, tick);

        var isIdle = goal.IsNone && legs.Values.All(l => l is GroundedLeg) && ramp.IsAtRest;
        var legStatuses = MaydayLegId.AllLegIds.ToDictionary(l => l, l => new LegStatus(
            Phase: legs[l] is GroundedLeg ? Phase.Grounded : Phase.Swinging,
            GroundPosition: PositionOf(legs[l]),
            RemainingTravel: remaining[l],
            SwingProgress: legs[l] is SwingingLeg s ? s.Progress : 0,
            BlockedBy: blocked[l],
            OutsideHardRegion: outside[l]));

        return new WalkingTickResult(
            new WalkingState(MaydayStructureSet<LegState>.FromLegDict(legs), ramp, appliedLean),
            MaydayStructureSet<Xyz>.FromLegDict(targets),
            new CoreStatus(
                isIdle,
                twist,
                twistClamped,
                appliedLean,
                MaydayStructureSet<LegStatus>.FromLegDict(legStatuses),
                tick.Reach.Lookups));
    }

    // Stages 2 to 6 for a goal with these footprints: plan each leg's step, re-aim the swings in the air, and lift
    // the legs that want to, most urgent first, while the checks allow. Updates legs and blocked in place.
    static void StepLegs(
        Dictionary<MaydayLegId, LegState> legs,
        Dictionary<MaydayLegId, Block> blocked,
        Dictionary<MaydayLegId, Length> remaining,
        Dictionary<MaydayLegId, Xyz> footprints,
        Twist twist,
        Transform lean,
        Tick tick)
    {
        // Stages 2 and 3: each leg's step length and landing point.
        var steps = MaydayLegId.AllLegIds.ToDictionary(l => l, l => PlanStep(l, footprints[l], twist, lean, tick));

        // Stage 6, for the feet already in the air: re-aim at a landing point that moved.
        foreach (var (legId, swinging) in Swinging(legs).ToList())
            ReAim(legId, swinging, steps[legId].Landing, lean, tick).IfSome(s => legs[legId] = s);

        // Stages 4 and 5.
        var wanting = Grounded(legs)
            .Select(g => (g.LegId, g.Leg, Distance: HorizontalDistance(g.Leg.Position, steps[g.LegId].Landing)))
            .Where(g => WantsToLift(g.Leg, g.Distance, steps[g.LegId], remaining[g.LegId], twist, tick.Parameters))
            .OrderBy(g => remaining[g.LegId])
            .ThenByDescending(g => g.Distance)
            .ThenBy(g => System.Array.IndexOf(Ring, g.LegId))
            .ToList();
        foreach (var (legId, grounded, distance) in wanting)
        {
            if (Swinging(legs).Count() >= MaxLegsInAir)
            {
                blocked[legId] = Block.LegsInAir;
                continue;
            }

            var (lifted, block) = Lift(legId, grounded, distance, steps[legId].Landing, twist, lean, tick);
            if (lifted is not null)
                legs[legId] = lifted;
            blocked[legId] = block;
        }
    }

    // Stage 9: each tip in the thorax frame, and whether it lies outside its hard region. Keeps in legs the posture
    // the lookup gives each tip, which its next lookup starts from.
    static (Dictionary<MaydayLegId, Xyz> Targets, Dictionary<MaydayLegId, bool> Outside) Emit(
        Dictionary<MaydayLegId, LegState> legs, Transform lean, Tick tick)
    {
        var targets = new Dictionary<MaydayLegId, Xyz>();
        var outside = new Dictionary<MaydayLegId, bool>();
        foreach (var legId in MaydayLegId.AllLegIds)
        {
            var thoraxFrame = (Transform.FromXyz(PositionOf(legs[legId])) - lean).Xyz;
            var legFrame = thoraxFrame.ViewedFrom(legId);
            targets[legId] = thoraxFrame;
            outside[legId] = !tick.Regions.InHard(legId, legFrame);
            legs[legId] = legs[legId] with
            {
                LastCommandedPosture = tick.Reach.PostureFor(legId, legFrame, legs[legId].LastCommandedPosture),
            };
        }

        return (targets, outside);
    }

    // What one tick works with, the reach counting its lookups.
    sealed record Tick(
        WalkingParameters Parameters, LegRegions Regions, CountingLegReach Reach, RotationalSpeed JointSpeedHeadroom);

    // A leg's landing point, and the step length it was placed for.
    sealed record StepPlan(Xyz Landing, Length StepLength);

    static Twist Planar(Twist twist) =>
        new(
            new XyzSpeed(twist.Xyz.X, twist.Xyz.Y, Speed.Zero),
            new RpySpeed(RotationalSpeed.Zero, RotationalSpeed.Zero, twist.Rpy.Y));

    // The twist scaled down so that no footprint drifts faster than the cap, and whether it was.
    static (Twist Twist, bool Clamped) CapFootDrift(Twist twist, IEnumerable<Xyz> footprints)
    {
        var fastest = footprints.Max(f => GroundMotion.DriftSpeed(f, twist));
        if (fastest <= FootDriftCap)
            return (twist, false);

        var factor = FootDriftCap / fastest;
        return (
            new Twist(
                new XyzSpeed(twist.Xyz.X * factor, twist.Xyz.Y * factor, Speed.Zero),
                new RpySpeed(RotationalSpeed.Zero, RotationalSpeed.Zero, twist.Rpy.Y * factor)),
            true);
    }

    // A leg is either grounded or swinging.
    static LegState Advance(LegState leg, Twist twist, TimeSpan dt) =>
        leg switch
        {
            SwingingLeg s when s.SinceLift + dt >= s.Swing.Duration =>
                new GroundedLeg(s.Swing.Landing, s.LastCommandedPosture),
            SwingingLeg s => s with { SinceLift = s.SinceLift + dt },
            _ => ((GroundedLeg)leg) with { Position = GroundMotion.Moved(((GroundedLeg)leg).Position, twist, dt) },
        };

    // The step length for the drift at the footprint, and the footprint moved half a step back along its drift path,
    // so the foot drifts from half a step on one side of its footprint to half a step on the other.
    static StepPlan PlanStep(MaydayLegId legId, Xyz footprint, Twist twist, Transform lean, Tick tick)
    {
        var driftSpeed = GroundMotion.DriftSpeed(footprint, twist);
        if (driftSpeed <= Speed.Zero)
            return new StepPlan(footprint, Length.Zero);

        var longest = tick.Regions.MaxStep(legId, footprint, twist, lean, tick.Parameters);
        var stepLength = StepLength.For(driftSpeed, longest, tick.Parameters);
        var landing = stepLength > Length.Zero
            ? GroundMotion.March(footprint, GroundMotion.Reversed(twist), stepLength / 2).First()
            : footprint;

        return new StepPlan(landing, stepLength);
    }

    static bool WantsToLift(
        GroundedLeg leg, Length distance, StepPlan step, Length remaining, Twist twist, WalkingParameters parameters)
    {
        var threshold = step.StepLength > parameters.SettleTolerance ? step.StepLength : parameters.SettleTolerance;
        if (distance >= threshold)
            return true;

        var driftSpeed = GroundMotion.DriftSpeed(leg.Position, twist);
        var swing = SwingPath.NominalDuration(distance, driftSpeed, parameters);
        return remaining < Length.FromMeters(driftSpeed.MetersPerSecond * swing.TotalSeconds);
    }

    // The leg lifted on a swing to its landing point, at the shortest duration from the nominal one, by ticks up to
    // the longest, that turns no joint too fast; or, with no leg, why it cannot lift.
    static (SwingingLeg? Lifted, Block Block) Lift(
        MaydayLegId legId, GroundedLeg leg, Length distance, Xyz landing, Twist twist, Transform lean, Tick tick)
    {
        var parameters = tick.Parameters;
        var nominal = SwingPath.NominalDuration(distance, GroundMotion.DriftSpeed(leg.Position, twist), parameters);
        var swing = SwingPath.Between(leg.Position, landing, nominal, parameters);
        if (!StaysInHardRegion(legId, swing, TimeSpan.Zero, lean, tick))
            return (null, Block.SwingReach);

        var fitting = Durations(nominal, parameters.MaxSwingDuration)
            .Select(d => d == nominal ? swing : swing.Lengthened(d))
            .FirstOrDefault(s => TurnsWithinLimit(legId, s, TimeSpan.Zero, leg.LastCommandedPosture, lean, tick));

        return fitting is null
            ? (null, Block.SwingJointSpeed)
            : (new SwingingLeg(fitting, TimeSpan.Zero, leg.LastCommandedPosture), Block.None);
    }

    // The swing re-aimed at a landing point that moved, when the re-aim is allowed and passes the checks of a lift.
    static Option<SwingingLeg> ReAim(MaydayLegId legId, SwingingLeg leg, Xyz landing, Transform lean, Tick tick)
    {
        if (HorizontalDistance(leg.Swing.Landing, landing) < LeastReAim)
            return None;

        return leg.Swing.ReAimed(landing, leg.SinceLift, SampleInterval)
            .Filter(s => StaysInHardRegion(legId, s, leg.SinceLift, lean, tick)
                && TurnsWithinLimit(legId, s, leg.SinceLift, leg.LastCommandedPosture, lean, tick))
            .Map(s => leg with { Swing = s });
    }

    // From the nominal duration by ticks while below the longest, then the longest.
    static IEnumerable<TimeSpan> Durations(TimeSpan nominal, TimeSpan longest)
    {
        for (var d = nominal; d < longest; d += SampleInterval)
            yield return d;
        yield return longest;
    }

    // The swing's positions in each leg's frame at the commanded instants from sinceLift: every sample interval
    // until it lands, then where it lands.
    static IEnumerable<Xyz> LegFrameSamples(MaydayLegId legId, SwingPath swing, TimeSpan sinceLift, Transform lean)
    {
        for (var t = sinceLift; t < swing.Duration; t += SampleInterval)
            yield return InLegFrame(legId, swing.PositionAt(t), lean);
        yield return InLegFrame(legId, swing.Landing, lean);
    }

    static bool StaysInHardRegion(MaydayLegId legId, SwingPath swing, TimeSpan sinceLift, Transform lean, Tick tick) =>
        LegFrameSamples(legId, swing, sinceLift, lean).All(p => tick.Regions.InHard(legId, p));

    // Whether no joint turns faster than the headroom between consecutive samples, looked up starting from the posture
    // last commanded to the leg.
    static bool TurnsWithinLimit(
        MaydayLegId legId, SwingPath swing, TimeSpan sinceLift, MaydayLegPosture start, Transform lean, Tick tick)
    {
        var largestTurn = tick.JointSpeedHeadroom * SampleInterval;
        var previous = start;
        foreach (var sample in LegFrameSamples(legId, swing, sinceLift, lean))
        {
            var posture = tick.Reach.PostureFor(legId, sample, previous);
            if (Turn(previous.CoxaAngle, posture.CoxaAngle) > largestTurn
                || Turn(previous.FemurAngle, posture.FemurAngle) > largestTurn
                || Turn(previous.TibiaAngle, posture.TibiaAngle) > largestTurn)
                return false;

            previous = posture;
        }

        return true;
    }

    // How far a joint turns between two angles, the short way round.
    static Angle Turn(Angle from, Angle to)
    {
        var turn = (to - from).Revolutions;
        return Angle.FromRevolutions(Math.Abs(turn - Math.Round(turn)));
    }

    // One tick toward the goal's lean along the straight path that reaches it when it should arrive, at most the
    // lean rate limits allow.
    static Transform LeanStep(
        Transform applied, Transform goal, TimeSpan arrivesIn, TimeSpan dt, WalkingParameters parameters)
    {
        var onPath = arrivesIn <= dt ? 1.0 : dt / arrivesIn;
        var candidate = applied.InDirectionTo(goal, onPath);
        var shift = (candidate.Xyz - applied.Xyz).Length;
        var rotation = (candidate - applied).Q.Angle;
        var largestShift = Length.FromMeters(parameters.LeanShiftRate.MetersPerSecond * dt.TotalSeconds);
        var largestRotation = parameters.LeanRotationRate * dt;
        var withinRates = Math.Min(
            1.0,
            Math.Min(
                shift > largestShift ? largestShift / shift : 1.0,
                rotation > largestRotation ? largestRotation / rotation : 1.0));

        return withinRates == 1.0 ? candidate : applied.InDirectionTo(goal, onPath * withinRates);
    }

    static IEnumerable<(MaydayLegId LegId, GroundedLeg Leg)> Grounded(Dictionary<MaydayLegId, LegState> legs) =>
        legs.Where(l => l.Value is GroundedLeg).Select(l => (l.Key, (GroundedLeg)l.Value));

    static IEnumerable<(MaydayLegId LegId, SwingingLeg Leg)> Swinging(Dictionary<MaydayLegId, LegState> legs) =>
        legs.Where(l => l.Value is SwingingLeg).Select(l => (l.Key, (SwingingLeg)l.Value));

    // A leg is either grounded or swinging.
    static Xyz PositionOf(LegState leg) => leg is SwingingLeg s ? s.Position : ((GroundedLeg)leg).Position;

    // The thorax-frame point is the ground point less the lean, then it is seen from the leg.
    static Xyz InLegFrame(MaydayLegId legId, Xyz groundPoint, Transform lean) =>
        (Transform.FromXyz(groundPoint) - lean).Xyz.ViewedFrom(legId);

    static Length HorizontalDistance(Xyz a, Xyz b) =>
        Length.FromMeters(Math.Sqrt(Math.Pow((a.X - b.X).Meters, 2) + Math.Pow((a.Y - b.Y).Meters, 2)));

    // The posture lookups of a reach, counted. The core asks the regions, not the reach, what it covers.
    sealed class CountingLegReach(LegReach reach)
    {
        public int Lookups { get; private set; }

        public MaydayLegPosture PostureFor(MaydayLegId legId, Xyz legFrameTip, MaydayLegPosture startingPosture)
        {
            Lookups++;
            return reach.PostureFor(legId, legFrameTip, startingPosture);
        }
    }
}
