using LanguageExt;
using RobotDomain.Geometry;
using RobotDomain.Time;
using UnitsNet;
using static Mayday.Domain.MotionPlanning.MaydayPlannerStatus;
using Length = UnitsNet.Length;

namespace Mayday.Domain.MotionPlanning;

/// <summary>
/// Stands Mayday up from sitting on its belly, and sits it down again, without dragging a loaded foot over the floor:
/// the feet move only while the belly carries the body, and the body rises and lowers straight up and down over feet
/// that stay where they are. Moving the feet through the air goes through the direct motion commander; raising the
/// body, and lowering it as far as the reach budget lets the planner, goes through the planner, which keeps grounded
/// feet in place; the commander lowers it the rest of the way, straight down over the feet. The body rises and lowers at
/// <see cref="RiseStanceRadius"/>, where the low body reaches its feet; the planner steps the feet between it and the
/// default width while the body stands.
/// </summary>
/// <param name="commander">Moves the legs while the planner is idle.</param>
/// <param name="planner">The robot's planner. It must have been started: its loop ticks while standing and sitting.</param>
/// <param name="timeProvider">Times the moves and the waits.</param>
public class StandUpSitDown(
    MaydayDirectMotionCommander commander,
    MaydayMotionPlanner planner,
    TimeProvider timeProvider)
{
    /// <summary>How long each move of the legs through the air takes.</summary>
    public static readonly TimeSpan MoveDuration = TimeSpan.FromSeconds(2);

    /// <summary>How long the body takes to rise from the feet's hover height to standing.</summary>
    public static readonly TimeSpan RiseDuration = TimeSpan.FromSeconds(4);

    /// <summary>How long the planner takes to lower the body as far as its reach budget lets it.</summary>
    public static readonly TimeSpan LowerDuration = TimeSpan.FromSeconds(3);

    /// <summary>How long the last part of the lowering, done by the commander, takes.</summary>
    // The commander lowers the loaded body from the planner's lowest height, 0.105 m, to the hover, 0.030 m: 0.075 m
    // at 0.01 m/s, as slowly as it lowered its last 0.020 m from the old 0.08 m standing height.
    public static readonly TimeSpan LandDuration = TimeSpan.FromSeconds(7.5);

    /// <summary>How far below the coxa mounts the feet hover before the body rises, and after it has sat down.</summary>
    // Sitting holds the tips 0.034 m below the mounts with the belly on the floor, so tips higher than that are in the
    // air.
    public static readonly Length HoverDepth = Length.FromMeters(0.030);

    /// <summary>
    /// The stance width the body rises and lowers at, wider than <see cref="Stance.DefaultStanceRadius"/>: there every
    /// foot is in its leg's reach at every body height from <see cref="HoverDepth"/> to standing.
    /// </summary>
    // With the body as low as HoverDepth, the hard regions hold the footprints only from about 0.245 m wide; the
    // default 0.215 m footprints only from about 0.09 m up. At 0.25 m every footprint is at least 0.0055 m inside its
    // hard region from the hover height to 0.12 m, so the feet the planner seeds where the joints put them, which the
    // posture map misses by about 0.002 m, are in reach and the rise is never held. It lies inside
    // WalkingParameters.StanceWidthRange, so the planner walks it unclamped and no foot steps while the body is low.
    public static readonly Length RiseStanceRadius = Length.FromMeters(0.25);

    // Standing at the rise width: the goal the body rises to before the feet step in to the default width.
    static readonly Motion AtRiseWidth = Motion.StandingStill with { StanceRadius = RiseStanceRadius };

    // The planner may lower the body only as far as its reach budget allows below the standing lean; a hair less, so
    // rounding never clamps the goal.
    static readonly Length LowestPlannedHeight =
        Motion.StandingStill.Lean.Xyz.Z - ReachBudget.Measured.MaxShift + Length.FromMeters(0.001);

    // The planner's first tick with a goal waits for the legs' regions, which takes up to about 2 s.
    static readonly TimeSpan PlannerTimeout = TimeSpan.FromMinutes(1);
    static readonly TimeSpan SettleTimeout = TimeSpan.FromSeconds(15);
    static readonly TimeSpan IdleTimeout = TimeSpan.FromSeconds(5);

    // The planner's tick: its status cannot change faster, and the landing ramp needs no finer steps.
    static readonly TimeSpan PollInterval = TrackingMaydayMotionPlanner.Tick;

    // Near enough to the goal lean that the body has arrived.
    static readonly Length LeanTolerance = Length.FromMeters(0.001);

    /// <summary>
    /// Stands Mayday up from sitting on its belly, blocking until it stands on its footprints at
    /// <see cref="Motion.StandingStill"/>: sets <see cref="MaydayLegPosture.Sitting"/>, moves every tip through the air
    /// to <see cref="HoverDepth"/> below the coxa mounts, over its footprint at <see cref="RiseStanceRadius"/>, then
    /// sets the standing goal at that width, arriving <see cref="RiseDuration"/> after the planner takes over, and
    /// waits until the planner holds the body at its lean; then sets the standing goal and waits until the planner has
    /// stepped every foot to its footprint. The feet touch down wherever the floor is on the way up. The standing goal
    /// stays set. The planner must be idle, with no goal.
    /// </summary>
    /// <exception cref="OperationCanceledException">
    /// <paramref name="ct"/> was cancelled; the planner's goal is cleared if this set it.
    /// </exception>
    /// <exception cref="TimeoutException">
    /// The planner did not take over, or the body did not reach the standing lean, within a minute each; or the feet
    /// did not step to their footprints within 15 s.
    /// </exception>
    /// <exception cref="InvalidOperationException">The planner was not idle.</exception>
    public void StandUp(CancellationToken ct)
    {
        MoveAndWait(() => commander.SetPosture(timeProvider.ScheduleIn(MaydayLegPosture.Sitting, MoveDuration)), ct);
        MoveAndWait(() => commander.SetTipPositionsForLegs(timeProvider.ScheduleIn(HoverTips(), MoveDuration)), ct);

        try
        {
            // Set again until the planner has taken over, so the rise lasts its duration from then: its first tick
            // waits for the legs' regions, and a goal already due by then would rise at the full lean shift rate.
            // Setting a goal on the idle planner clears its applied lean until it takes over.
            void SetStandingGoal()
            {
                ct.ThrowIfCancellationRequested();
                planner.Goal = timeProvider.ScheduleIn(AtRiseWidth, RiseDuration);
            }

            SetStandingGoal();
            WaitUntil(
                status => status.AppliedLean.IsSome, PlannerTimeout, "take over", ct, whileWaiting: SetStandingGoal);
            WaitUntil(status => AtLean(status, AtRiseWidth.Lean), PlannerTimeout, "rise to standing", ct);

            // Standing, the feet step in through the air, a few at a time.
            planner.Goal = timeProvider.ScheduleIn(Motion.StandingStill, MoveDuration);
            WaitUntil(status => SettledAt(status, Motion.StandingStill), SettleTimeout, "settle at the footprints", ct);
        }
        catch (OperationCanceledException)
        {
            planner.Goal = Option<Timed<Motion>>.None;
            throw;
        }
    }

    /// <summary>
    /// Sits Mayday down on its belly, blocking until every leg is at <see cref="MaydayLegPosture.Sitting"/>: sets the
    /// standing goal at <see cref="RiseStanceRadius"/> and waits until every foot is down at its footprint at that
    /// width, lowers the body through the planner as far as the measured reach budget allows, clears the goal and waits
    /// until the planner is idle, raises every tip straight up to <see cref="HoverDepth"/> below the coxa mounts, so
    /// the belly lands and the feet lift, then sets
    /// <see cref="MaydayLegPosture.Sitting"/>. If the planner never took over, as when a stand-up was stopped before the
    /// body rose, the belly still carries the body: it clears any goal and moves the legs through the air to
    /// <see cref="MaydayLegPosture.Sitting"/>. The planner must be running and Mayday standing, or sitting after a
    /// stand-up that failed or was stopped; it is idle afterwards. Mayday must not have sat down since it last stood.
    /// </summary>
    /// <exception cref="OperationCanceledException"><paramref name="ct"/> was cancelled.</exception>
    /// <exception cref="TimeoutException">The feet did not settle, the body did not lower, or the planner did not turn idle in time.</exception>
    public void SitDown(CancellationToken ct)
    {
        if (planner.Status.AppliedLean.IsNone)
        {
            planner.Goal = Option<Timed<Motion>>.None;
            WaitUntil(status => status.IsIdle, IdleTimeout, "turn idle", ct);
            MoveAndWait(
                () => commander.SetPosture(timeProvider.ScheduleIn(MaydayLegPosture.Sitting, MoveDuration)), ct);
            return;
        }

        // Standing, the feet step out through the air, a few at a time.
        planner.Goal = timeProvider.ScheduleIn(AtRiseWidth, MoveDuration);
        WaitUntil(status => SettledAt(status, AtRiseWidth), SettleTimeout, "settle at the rise footprints", ct);

        var lowered = AtRiseWidth with
        {
            Lean = AtRiseWidth.Lean with
            {
                Xyz = AtRiseWidth.Lean.Xyz with { Z = LowestPlannedHeight },
            },
        };
        planner.Goal = timeProvider.ScheduleIn(lowered, LowerDuration);
        WaitUntil(status => AtLean(status, lowered.Lean), SettleTimeout, "lower the body", ct);
        var standing = planner.Status;

        planner.Goal = Option<Timed<Motion>>.None;
        WaitUntil(status => status.IsIdle, IdleTimeout, "turn idle", ct);

        var from = ThoraxFrameTips(standing);
        RampTips(from, from.Map(tip => tip with { Z = -HoverDepth }), LandDuration, ct);
        MoveAndWait(() => commander.SetPosture(timeProvider.ScheduleIn(MaydayLegPosture.Sitting, MoveDuration)), ct);
    }

    static MaydayStructureSet<Xyz> HoverTips() =>
        Stance.GetTipPositionsInThoraxFrameFor(AtRiseWidth with
        {
            Lean = AtRiseWidth.Lean with
            {
                Xyz = AtRiseWidth.Lean.Xyz with { Z = HoverDepth },
            },
        });

    // Every foot down within the settle tolerance of its footprint at the motion's width, where none steps again, and
    // the body at the motion's lean.
    static bool SettledAt(MaydayPlannerStatus status, Motion motion) =>
        AtLean(status, motion.Lean)
        && status.Legs.Exists(legs => MaydayLegId.AllLegIds.All(legId =>
        {
            var footprint = Stance.GetFootprintInGroundFrameFor(legId, motion.StanceRadius);
            var position = legs[legId].GroundPosition;
            return legs[legId].Phase == Phase.Grounded
                && (position with { Z = footprint.Z } - footprint).Length <= WalkingParameters.Default.SettleTolerance;
        }));

    static bool AtLean(MaydayPlannerStatus status, Transform lean) =>
        !status.IsSeeding
        && status.AppliedLean.Exists(applied => (applied.Xyz - lean.Xyz).Length <= LeanTolerance);

    // Where each grounded foot is, seen from the thorax under the applied lean.
    static MaydayStructureSet<Xyz> ThoraxFrameTips(MaydayPlannerStatus status)
    {
        var lean = status.AppliedLean.IfNone(() => throw new InvalidOperationException("The planner has no lean."));
        var legs = status.Legs.IfNone(() => throw new InvalidOperationException("The planner has no legs."));
        return legs.Map(leg => (Transform.FromXyz(leg.GroundPosition) - lean).Xyz);
    }

    // Moves the tips along straight lines in one command per tick, each arriving as the next is sent: one command
    // would turn each joint at a steady rate, which bends a loaded tip's path and drags it.
    void RampTips(MaydayStructureSet<Xyz> from, MaydayStructureSet<Xyz> to, TimeSpan duration, CancellationToken ct)
    {
        var steps = (int)Math.Ceiling(duration / PollInterval);
        for (var step = 1; step <= steps; step++)
        {
            var fraction = (double)step / steps;
            commander.SetTipPositionsForLegs(timeProvider.ScheduleIn(
                from.CombineWith(to, (a, b) => a + (b - a) * fraction), PollInterval));
            Delay(PollInterval, ct);
        }
    }

    void MoveAndWait(Action move, CancellationToken ct)
    {
        move();
        Delay(MoveDuration, ct);
    }

    void WaitUntil(
        Func<MaydayPlannerStatus, bool> condition,
        TimeSpan timeout,
        string what,
        CancellationToken ct,
        Action? whileWaiting = null)
    {
        var deadline = timeProvider.GetUtcNow() + timeout;
        while (!condition(planner.Status))
        {
            whileWaiting?.Invoke();
            if (timeProvider.GetUtcNow() > deadline)
            {
                var status = planner.Status;
                throw new TimeoutException(
                    $"The planner did not {what} within {timeout}: applied lean {status.AppliedLean}, lean held "
                    + $"{status.LeanHeld}, limiting leg {status.LimitingLeg}.");
            }

            Delay(PollInterval, ct);
        }
    }

    void Delay(TimeSpan duration, CancellationToken ct) =>
        Task.Delay(duration, timeProvider, ct).GetAwaiter().GetResult();
}
