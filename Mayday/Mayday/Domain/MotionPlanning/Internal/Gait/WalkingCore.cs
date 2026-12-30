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
/// with no clock, scheduler or hardware. Each tick it ramps the body's twist toward the goal's, as fast as the feet
/// allow, moves the grounded feet with the ground, lifts a leg whose foot has drifted a whole step or is running out
/// of room when the other feet hold the robot up, moves swinging feet along smooth paths, moves the lean toward the
/// goal's while the feet keep reach and stability, and emits where every tip should be.
/// </summary>
public static class WalkingCore
{
    /// <summary>
    /// The interval swings are checked at, before a lift: the planner's tick, at which their samples are commanded.
    /// </summary>
    public static readonly TimeSpan SampleInterval = TimeSpan.FromMilliseconds(50);

    // The tie-break in urgency, and the order of the legs around the body: from front-left, counter-clockwise seen
    // from above. Legs next to each other in it, the first and last included, are neighbours.
    static readonly MaydayLegId[] Ring =
    [
        MaydayLegId.LeftFront, MaydayLegId.LeftCenter, MaydayLegId.LeftBack,
        MaydayLegId.RightBack, MaydayLegId.RightCenter, MaydayLegId.RightFront,
    ];

    // A re-aim moves the landing point at least this far; nearer landing points are kept, so rounding does not
    // re-plan a swing every tick.
    static readonly Length LeastReAim = Length.FromMillimeters(0.1);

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
    /// <list type="bullet">
    /// <item><b>Stance width.</b> The goal's stance width is clamped to
    /// <see cref="WalkingParameters.StanceWidthRange"/> and sets the footprints; a change of width moves the landing
    /// points, so the feet step to the new footprints by the lift rules below.</item>
    /// <item><b>Low body.</b> While the lean or its goal is below <see cref="WalkingParameters.LowBodyHeight"/>, the
    /// stance is at least <see cref="WalkingParameters.LowStanceWidth"/> wide and the body does not walk or turn. The
    /// lean goes below that height only once every foot stands where it is in reach at the goal's lean.</item>
    /// <item><b>Walking low.</b> While the goal walks or turns with the lean or its goal below
    /// <see cref="WalkingParameters.LowWalkingHeight"/>, the stance is at least as wide too.</item>
    /// <item><b>Twist.</b> The goal's twist is scaled down to <see cref="WalkingParameters.MaxSpeed"/> and
    /// <see cref="WalkingParameters.MaxTurnRate"/>, then by the body-speed factor the last tick left, and ramped
    /// toward.</item>
    /// <item><b>Lifts.</b> A leg wants to lift when its foot is a whole step from its landing point, or at least
    /// <see cref="WalkingParameters.SettleTolerance"/> from it, when its remaining travel is shorter than it drifts
    /// during one swing, or when its foot is outside its hard region, at the lean or at a low goal's lean, and its landing
    /// point inside, or when its foot is more than the settle tolerance above the ground. Legs lift most urgent first: least remaining travel, then farthest from the landing point,
    /// then in ring order from the front-left. A leg lifts only when no neighbour is in the air, fewer than
    /// <see cref="WalkingParameters.MaxLegsInAir"/> legs swing, its whole swing stays in its hard region or, from
    /// outside it, enters it once and lands in it, its swing,
    /// lengthened by ticks up to <see cref="WalkingParameters.MaxSwingDuration"/> as needed, turns no joint too fast,
    /// it keeps <see cref="LegClearance.Least"/> from the legs on the ground, stepping shorter if need be, and the centre
    /// of mass stays <see cref="WalkingParameters.StabilityMargin"/> inside the other grounded feet throughout
    /// that swing, the body moving at the ramp's target twist. The foot rises to
    /// <see cref="WalkingParameters.LiftHeight"/>, or less where the leg's reach or joint speed asks for it.</item>
    /// <item><b>Body speed.</b> The factor the next tick ramps toward is set by the grounded foot with the least
    /// travel left to its hard region's edge for its drift (<see cref="BodySpeedLimit"/>).</item>
    /// <item><b>Lean.</b> One rate-limited step toward the goal's lean, held when it would take a foot out of reach or
    /// leave the most urgent grounded leg no room to lift (<see cref="LeanLimiter"/>), or turn a swinging leg's joint
    /// too fast.</item>
    /// </list>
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

        // The body is low, or about to be: the feet stand wide enough to reach the ground there, and do not walk.
        var isLow = goal.Exists(g => IsLow(g.Lean, parameters) || IsLow(state.AppliedLean, parameters));

        var needsLowStance = isLow || goal.Exists(g => WalksLow(g, state.AppliedLean, parameters));

        // The footprints at the goal's stance width, clamped to the widths the legs have room to step at.
        var width = goal.Map(g => ClampedWidth(g.StanceWidth, parameters.StanceWidthRange))
            .Map(w => needsLowStance && w.Width < parameters.LowStanceWidth
                ? (Width: parameters.LowStanceWidth, w.Clamped)
                : w);
        var footprints = width.Map(w => MaydayLegId.AllLegIds.ToDictionary(
            l => l, l => Stance.GetFootprintInGroundFrameFor(l, w.Width)));

        // Stage 1: ramp toward the goal's twist, capped, and scaled by what the feet allowed on the last tick.
        var requested = goal.Map(g => Planar(g.Twist)).IfNone(Twist.Zero);
        var (commanded, twistClamped) = isLow ? (Twist.Zero, requested != Twist.Zero) : Capped(requested, parameters);
        var ramp = state.Ramp.Next(Scaled(commanded, state.BodySpeedFactor), dt, parameters);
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

        // Stages 2 and 3: each leg's step length and landing point. Then stages 4 to 6.
        var steps = footprints.Map(fp => MaydayLegId.AllLegIds.ToDictionary(
            l => l, l => PlanStep(l, fp[l], twist, lean, tick)));
        // The leans every foot must reach its landing point at: the applied one, and a low goal's before going there.
        Transform[] leansToReach = [lean, .. goal.Map(g => g.Lean).Filter(l => IsLow(l, parameters))];
        steps.IfSome(st => StepLegs(legs, blocked, remaining, st, twist, ramp.Target, lean, leansToReach, tick));

        // Stage 7: how fast the feet left on the ground let the body move next tick.
        var limit = footprints.IsSome ? LimitBodySpeed(legs, commanded, lean, tick) : BodySpeedLimit.None;

        // Stage 8: one step toward the goal's lean, where the feet and joints allow it.
        var nextToLift = steps.Bind(st => NextToLift(legs, remaining, st));
        var (appliedLean, leanHeld) = goal.Match(
            g => StepLean(g, lean, legs, nextToLift, dt, jointSpeedLimit, tick),
            () => (lean, false));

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
            new WalkingState(MaydayStructureSet<LegState>.FromLegDict(legs), ramp, appliedLean, limit.Factor),
            MaydayStructureSet<Xyz>.FromLegDict(targets),
            new CoreStatus(
                isIdle,
                twist,
                twistClamped,
                appliedLean,
                leanHeld,
                width.Map(w => w.Width),
                width.Exists(w => w.Clamped),
                limit.Factor,
                limit.LimitingLeg,
                MaydayStructureSet<LegStatus>.FromLegDict(legStatuses),
                tick.Reach.Lookups));
    }

    static (Length Width, bool Clamped) ClampedWidth(Length width, (Length Min, Length Max) range) =>
        width < range.Min ? (range.Min, true)
        : width > range.Max ? (range.Max, true)
        : (width, false);

    static bool IsLow(Transform lean, WalkingParameters parameters) => lean.Xyz.Z < parameters.LowBodyHeight;

    // Whether the goal walks or turns with the body, now or at the goal's lean, too low to walk at a narrow stance.
    static bool WalksLow(WalkingGoal goal, Transform applied, WalkingParameters parameters) =>
        Moves(goal.Twist)
        && UnitMath.Min(goal.Lean.Xyz.Z, applied.Xyz.Z) < parameters.LowWalkingHeight;

    // Compares numbers: UnitsNet takes 0 cm/s and 0 m/s for different speeds.
    static bool Moves(Twist twist) =>
        twist.Xyz.X.MetersPerSecond != 0
        || twist.Xyz.Y.MetersPerSecond != 0
        || twist.Rpy.Y.RevolutionsPerSecond != 0;

    // The goal's lean; or, while it is low and some foot is not yet grounded where it is in reach there, that lean no
    // lower than the low body height, or than the body is already. Feet that still had to step out from under a low
    // body could not: their swings would leave the hard region.
    static Transform LeanGoalFor(Transform goal, Transform applied, Dictionary<MaydayLegId, LegState> legs, Tick tick)
    {
        if (!IsLow(goal, tick.Parameters)
            || legs.All(l => l.Value is GroundedLeg g
                && tick.Regions.InHard(l.Key, LegFrame.ViewOf(l.Key, goal)(g.Position))))
            return goal;

        var floor = IsLow(applied, tick.Parameters) ? applied.Xyz.Z : tick.Parameters.LowBodyHeight;
        return goal.Xyz.Z < floor ? goal with { Xyz = goal.Xyz with { Z = floor } } : goal;
    }

    // Stages 4 to 6 for these steps: re-aim the swings in the air, and lift the legs that want to, most urgent
    // first, while the checks allow. Updates legs and blocked in place.
    static void StepLegs(
        Dictionary<MaydayLegId, LegState> legs,
        Dictionary<MaydayLegId, Block> blocked,
        Dictionary<MaydayLegId, Length> remaining,
        Dictionary<MaydayLegId, StepPlan> steps,
        Twist twist,
        Twist targetTwist,
        Transform lean,
        IReadOnlyList<Transform> leansToReach,
        Tick tick)
    {
        // Stage 6, for the feet already in the air: re-aim at a landing point that moved.
        foreach (var (legId, swinging) in Swinging(legs).ToList())
            ReAim(legId, swinging, steps[legId].Landing, targetTwist, lean, legs, tick).IfSome(s => legs[legId] = s);

        // Stages 4 and 5.
        var wanting = ByUrgency(Grounded(legs), remaining, steps)
            .Where(g => WantsToLift(g.Leg, g.Distance, steps[g.LegId], remaining[g.LegId], twist, tick.Parameters)
                || leansToReach.Any(l => CanStepIntoReach(g.LegId, g.Leg, steps[g.LegId], l, tick)))
            .ToList();
        foreach (var (legId, grounded, distance) in wanting)
        {
            // The whole step; or, when another leg is in the way, the longest shorter one that keeps clear of it.
            (SwingingLeg? lifted, var block) = (null, Block.LegClearance);
            foreach (var share in StepShares.TakeWhile(_ => block == Block.LegClearance))
                (lifted, block) = Lift(
                    legId, grounded, distance, Between(steps[legId].Footprint, steps[legId].Landing, share), twist,
                    targetTwist, lean, legs, tick);
            if (lifted is not null)
                legs[legId] = lifted;
            blocked[legId] = block;
        }
    }

    // The shares of a step's way ahead of its footprint tried when another leg is in the way, longest first.
    static readonly double[] StepShares = [1, 0.75, 0.5, 0.25, 0];

    static Xyz Between(Xyz from, Xyz to, double share) =>
        new(from.X + (to.X - from.X) * share, from.Y + (to.Y - from.Y) * share, from.Z + (to.Z - from.Z) * share);

    // Whether the swing keeps clear of the other legs, those on the ground drifting at the twist, or comes no nearer to
    // one than it is already.
    static bool KeepsClear(
        MaydayLegId legId, SwingPath swing, TimeSpan sinceLift, Twist twist, Transform lean,
        Dictionary<MaydayLegId, LegState> legs)
    {
        var path = swing.PositionsFrom(sinceLift, SampleInterval).ToList();
        return Grounded(legs).Where(g => g.LegId != legId).All(g =>
        {
            var least = UnitMath.Min(
                LegClearance.Least, LegClearance.Between(legId, path[0], g.LegId, g.Leg.Position, lean));
            return path.Select((foot, i) => LegClearance.Between(
                    legId, foot, g.LegId, GroundMotion.Moved(g.Leg.Position, twist, SampleInterval * i), lean))
                .All(d => d >= least);
        });
    }

    // Most urgent first: least remaining travel, then farthest from the landing point, then in ring order.
    static IEnumerable<(MaydayLegId LegId, GroundedLeg Leg, Length Distance)> ByUrgency(
        IEnumerable<(MaydayLegId LegId, GroundedLeg Leg)> grounded,
        Dictionary<MaydayLegId, Length> remaining,
        Dictionary<MaydayLegId, StepPlan> steps) =>
        grounded
            .Select(g => (g.LegId, g.Leg, Distance: HorizontalDistance(g.Leg.Position, steps[g.LegId].Landing)))
            .OrderBy(g => remaining[g.LegId])
            .ThenByDescending(g => g.Distance)
            .ThenBy(g => System.Array.IndexOf(Ring, g.LegId));

    // The grounded leg the lean must leave room to lift: the most urgent one.
    static Option<MaydayLegId> NextToLift(
        Dictionary<MaydayLegId, LegState> legs,
        Dictionary<MaydayLegId, Length> remaining,
        Dictionary<MaydayLegId, StepPlan> steps) =>
        ByUrgency(Grounded(legs), remaining, steps)
            .Select(g => Some(g.LegId))
            .DefaultIfEmpty(None)
            .First();

    // Stage 7, over the legs grounded after this tick's lifts, at the capped commanded twist.
    static BodySpeedLimit LimitBodySpeed(
        Dictionary<MaydayLegId, LegState> legs,
        Twist commanded,
        Transform lean,
        Tick tick)
    {
        return BodySpeedLimit.For(
            Grounded(legs).Select(g => (
                g.LegId,
                tick.Regions.HardTravel(g.LegId, g.Leg.Position, commanded, lean),
                GroundMotion.DriftSpeed(g.Leg.Position, commanded))),
            commanded,
            tick.Parameters);
    }

    // Stage 8: one step toward the goal's lean, unless it takes a foot out of reach, leaves no leg room to lift or turns
    // a swinging leg's joint too fast. A low goal is approached down to the low body height until every foot stands
    // where it reaches there.
    static (Transform Lean, bool Held) StepLean(
        WalkingGoal goal,
        Transform applied,
        Dictionary<MaydayLegId, LegState> legs,
        Option<MaydayLegId> nextToLift,
        TimeSpan dt,
        RotationalSpeed jointSpeedLimit,
        Tick tick)
    {
        var next = LeanLimiter.Next(
            applied, LeanGoalFor(goal.Lean, applied, legs, tick), goal.LeanArrivesIn, dt, legs, nextToLift, tick.Regions,
            tick.Parameters, SampleInterval);

        // A swing is planned at a lean that stands still; the lean waits while moving it too would turn a joint too fast.
        return next.Lean != applied && TurnsTooFast(legs, next.Lean, jointSpeedLimit, tick) ? (applied, true) : next;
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
    sealed record StepPlan(Xyz Footprint, Xyz Landing, Length StepLength);

    static Twist Planar(Twist twist) =>
        new(
            new XyzSpeed(twist.Xyz.X, twist.Xyz.Y, Speed.Zero),
            new RpySpeed(RotationalSpeed.Zero, RotationalSpeed.Zero, twist.Rpy.Y));

    // The twist scaled down, keeping its direction and curvature, so it neither walks faster than MaxSpeed nor turns
    // faster than MaxTurnRate; and whether it was.
    static (Twist Twist, bool Clamped) Capped(Twist twist, WalkingParameters parameters)
    {
        var speed = Speed.FromMetersPerSecond(Math.Sqrt(
            Math.Pow(twist.Xyz.X.MetersPerSecond, 2) + Math.Pow(twist.Xyz.Y.MetersPerSecond, 2)));
        var turnRate = RotationalSpeed.FromRadiansPerSecond(Math.Abs(twist.Rpy.Y.RadiansPerSecond));
        var factor = Math.Min(
            speed > parameters.MaxSpeed ? parameters.MaxSpeed / speed : 1,
            turnRate > parameters.MaxTurnRate ? parameters.MaxTurnRate / turnRate : 1);

        return factor < 1 ? (Scaled(twist, factor), true) : (twist, false);
    }

    static Twist Scaled(Twist twist, double factor) =>
        new(
            new XyzSpeed(twist.Xyz.X * factor, twist.Xyz.Y * factor, Speed.Zero),
            new RpySpeed(RotationalSpeed.Zero, RotationalSpeed.Zero, twist.Rpy.Y * factor));

    // A leg is either grounded or swinging.
    static LegState Advance(LegState leg, Twist twist, TimeSpan dt) =>
        leg switch
        {
            SwingingLeg s when s.SinceLift + dt >= s.Swing.Duration =>
                new GroundedLeg(s.Swing.Landing, s.LastCommandedPosture),
            SwingingLeg s => s with { SinceLift = s.SinceLift + dt },
            _ => ((GroundedLeg)leg) with { Position = GroundMotion.Moved(((GroundedLeg)leg).Position, twist, dt) },
        };

    // The step length for the drift at the footprint, and the landing point: the footprint moved back along its drift
    // path, so the foot drifts past its footprint, evenly on both sides where the leg has the room.
    static StepPlan PlanStep(MaydayLegId legId, Xyz footprint, Twist twist, Transform lean, Tick tick)
    {
        var driftSpeed = GroundMotion.DriftSpeed(footprint, twist);
        if (driftSpeed <= Speed.Zero)
            return new StepPlan(footprint, footprint, Length.Zero);

        var longest = tick.Regions.MaxStep(legId, footprint, twist, lean, tick.Parameters);
        var stepLength = StepLength.For(driftSpeed, longest, tick.Parameters);
        // Half the step ahead of the footprint, or less or more where the leg has more room on the other side.
        var parameters = tick.Parameters;
        var forward = tick.Regions.RemainingTravel(legId, footprint, twist, lean, parameters);
        var backward = tick.Regions.RemainingTravel(legId, footprint, GroundMotion.Reversed(twist), lean, parameters);
        var ahead = UnitMath.Min(UnitMath.Max(stepLength / 2, stepLength - forward), backward);

        var landing = ahead > Length.Zero
            ? GroundMotion.March(footprint, GroundMotion.Reversed(twist), ahead).First()
            : footprint;

        return new StepPlan(footprint, landing, stepLength);
    }

    static bool WantsToLift(
        GroundedLeg leg, Length distance, StepPlan step, Length remaining, Twist twist, WalkingParameters parameters)
    {
        // A foot in the air above its landing point still has to step down.
        if (leg.Position.Z > parameters.SettleTolerance)
            return true;

        var threshold = step.StepLength > parameters.SettleTolerance ? step.StepLength : parameters.SettleTolerance;
        if (distance >= threshold)
            return true;

        var driftSpeed = GroundMotion.DriftSpeed(leg.Position, twist);
        var swing = SwingPath.NominalDuration(distance, driftSpeed, parameters);
        return remaining < Length.FromMeters(driftSpeed.MetersPerSecond * swing.TotalSeconds);
    }

    // Whether the foot stands outside its hard region while its landing point is inside, however near.
    static bool CanStepIntoReach(MaydayLegId legId, GroundedLeg leg, StepPlan step, Transform lean, Tick tick) =>
        !tick.Regions.InHard(legId, LegFrame.ViewOf(legId, lean)(leg.Position))
        && tick.Regions.InHard(legId, LegFrame.ViewOf(legId, lean)(step.Landing));

    // The leg lifted on a swing to its landing point, as high as its reach and joint speed allow; or, with no leg, why
    // it cannot lift.
    static (SwingingLeg? Lifted, Block Block) Lift(
        MaydayLegId legId,
        GroundedLeg leg,
        Length distance,
        Xyz landing,
        Twist twist,
        Twist targetTwist,
        Transform lean,
        Dictionary<MaydayLegId, LegState> legs,
        Tick tick)
    {
        var parameters = tick.Parameters;
        if (Neighbours(legId).Any(n => legs[n] is SwingingLeg))
            return (null, Block.Neighbour);
        if (Swinging(legs).Count() >= parameters.MaxLegsInAir)
            return (null, Block.LegsInAir);

        var nominal = SwingPath.NominalDuration(distance, GroundMotion.DriftSpeed(leg.Position, twist), parameters);
        // At each lift height the leg reaches, the shortest swing that turns no joint too fast. A narrow stance or a low
        // body leaves less room above the ground. A longer swing is at other points at the ticks, so each duration is
        // checked for reach too.
        var reachable = LiftHeights(parameters)
            .Select(h => SwingPath.Between(leg.Position, landing, nominal, h))
            .Where(s => KeepsToHardRegion(legId, s, TimeSpan.Zero, lean, tick))
            .ToList();
        if (reachable.Count == 0)
            return (null, Block.SwingReach);

        var swings = reachable
            .Select(r => Durations(nominal, parameters.MaxSwingDuration)
                .Select(d => d == nominal ? r : r.Lengthened(d))
                .FirstOrDefault(s => KeepsToHardRegion(legId, s, TimeSpan.Zero, lean, tick)
                    && TurnsWithinLimit(legId, s, TimeSpan.Zero, leg.LastCommandedPosture, lean, tick)))
            .OfType<SwingPath>()
            .ToList();
        if (swings.Count == 0)
            return (null, Block.SwingJointSpeed);

        // The highest one that is not much slower than the quickest: a foot long in the air slows the whole walk.
        var fitting = swings.First(s => s.Duration <= swings.Min(q => q.Duration) + LongestExtraForHeight);
        if (!KeepsClear(legId, fitting, TimeSpan.Zero, targetTwist, lean, legs))
            return (null, Block.LegClearance);

        var holding = Grounded(legs).Where(g => g.LegId != legId).Select(g => g.Leg.Position).ToList();
        var margin = Stability.MarginOverSwing(holding, fitting.Duration, targetTwist, lean, parameters, SampleInterval);
        return margin < parameters.StabilityMargin
            ? (null, Block.Stability)
            : (new SwingingLeg(fitting, TimeSpan.Zero, leg.LastCommandedPosture), Block.None);
    }

    // The two legs beside this one around the body.
    static IEnumerable<MaydayLegId> Neighbours(MaydayLegId legId)
    {
        var i = System.Array.IndexOf(Ring, legId);
        return [Ring[(i + 1) % Ring.Length], Ring[(i + Ring.Length - 1) % Ring.Length]];
    }

    // The swing re-aimed at a landing point that moved, when the re-aim is allowed and passes the checks of a lift.
    static Option<SwingingLeg> ReAim(
        MaydayLegId legId, SwingingLeg leg, Xyz landing, Twist twist, Transform lean,
        Dictionary<MaydayLegId, LegState> legs, Tick tick)
    {
        if (HorizontalDistance(leg.Swing.Landing, landing) < LeastReAim)
            return None;

        return leg.Swing.ReAimed(landing, leg.SinceLift, SampleInterval)
            .Filter(s => KeepsClear(legId, s, leg.SinceLift, twist, lean, legs)
                && KeepsToHardRegion(legId, s, leg.SinceLift, lean, tick)
                && TurnsWithinLimit(legId, s, leg.SinceLift, leg.LastCommandedPosture, lean, tick))
            .Map(s => leg with { Swing = s });
    }

    // How much longer than the quickest swing a higher one may take. Measured on echo at 0.215 m and 0.25 m: with less,
    // feet rarely rise above the lowest lift; with no bound, walking sideways at 0.215 m drops from 0.034 to 0.030 m/s.
    static readonly TimeSpan LongestExtraForHeight = TimeSpan.FromSeconds(0.1);

    // From the lift height down to the lowest one.
    static IEnumerable<Length> LiftHeights(WalkingParameters parameters)
    {
        for (var h = parameters.LiftHeight; h > WalkingParameters.LowestLiftHeight; h -= Length.FromMeters(0.005))
            yield return h;
        yield return WalkingParameters.LowestLiftHeight;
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
    static IEnumerable<Xyz> LegFrameSamples(MaydayLegId legId, SwingPath swing, TimeSpan sinceLift, Transform lean) =>
        swing.PositionsFrom(sinceLift, SampleInterval).Select(LegFrame.ViewOf(legId, lean));

    // Whether the swing lands in the leg's hard region and never leaves it: one that starts outside, as a leg the
    // planner takes over may, enters it once.
    static bool KeepsToHardRegion(MaydayLegId legId, SwingPath swing, TimeSpan sinceLift, Transform lean, Tick tick)
    {
        var hasEntered = false;
        foreach (var sample in LegFrameSamples(legId, swing, sinceLift, lean))
        {
            var isInside = tick.Regions.InHard(legId, sample);
            if (hasEntered && !isInside)
                return false;
            hasEntered = isInside;
        }

        return hasEntered;
    }

    // Whether a swinging leg would turn a joint faster than the limit to be where it is at this lean this tick.
    static bool TurnsTooFast(
        Dictionary<MaydayLegId, LegState> legs, Transform lean, RotationalSpeed jointSpeedLimit, Tick tick) =>
        Swinging(legs).Any(l => LargestTurn(
                l.Leg.LastCommandedPosture,
                tick.Reach.PostureFor(
                    l.LegId, LegFrame.ViewOf(l.LegId, lean)(l.Leg.Position), l.Leg.LastCommandedPosture))
            > jointSpeedLimit * SampleInterval);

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
            if (LargestTurn(previous, posture) > largestTurn)
                return false;

            previous = posture;
        }

        return true;
    }

    // How far the joint that turns most turns between two postures.
    static Angle LargestTurn(MaydayLegPosture from, MaydayLegPosture to) =>
        UnitMath.Max(
            Turn(from.CoxaAngle, to.CoxaAngle),
            UnitMath.Max(Turn(from.FemurAngle, to.FemurAngle), Turn(from.TibiaAngle, to.TibiaAngle)));

    // How far a joint turns between two angles, the short way round.
    static Angle Turn(Angle from, Angle to)
    {
        var turn = (to - from).Revolutions;
        return Angle.FromRevolutions(Math.Abs(turn - Math.Round(turn)));
    }

    static IEnumerable<(MaydayLegId LegId, GroundedLeg Leg)> Grounded(Dictionary<MaydayLegId, LegState> legs) =>
        legs.Where(l => l.Value is GroundedLeg).Select(l => (l.Key, (GroundedLeg)l.Value));

    static IEnumerable<(MaydayLegId LegId, SwingingLeg Leg)> Swinging(Dictionary<MaydayLegId, LegState> legs) =>
        legs.Where(l => l.Value is SwingingLeg).Select(l => (l.Key, (SwingingLeg)l.Value));

    // A leg is either grounded or swinging.
    static Xyz PositionOf(LegState leg) => leg is SwingingLeg s ? s.Position : ((GroundedLeg)leg).Position;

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
