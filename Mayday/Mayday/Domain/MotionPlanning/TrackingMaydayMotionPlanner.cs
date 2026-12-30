using System.Diagnostics;
using LanguageExt;
using Mayday.Domain.MotionPlanning.Internal.Gait;
using RobotDomain.Geometry;
using RobotDomain.Motion;
using RobotDomain.Time;
using UnitsNet;
using static LanguageExt.Prelude;
using Length = UnitsNet.Length;
using Duration = UnitsNet.Duration;

namespace Mayday.Domain.MotionPlanning;

/// <summary>
/// Walks Mayday at the goal's twist and holds its lean and stance width, by stepping: the planner owns the feet.
/// Every <see cref="Tick"/> it moves the grounded feet with the ground, lifts a leg whose foot has drifted a whole step
/// or runs short of room, swings it along a smooth path, and sends every tip's target to the structure, arriving one
/// tick later. At zero twist the feet step home and stand, so a goal that only leans the body sways in place.
/// </summary>
/// <remarks>
/// <list type="bullet">
/// <item>Goals set through <see cref="Goal"/> have their lean clamped to the planner's <see cref="ReachBudget"/>.</item>
/// <item>A goal's stance width outside <see cref="WalkingParameters.StanceWidthRange"/> is walked at the nearest end of
/// it, and <see cref="Status"/> says so. A change of width moves the footprints, and the feet step to them a few at a
/// time, standing or walking.</item>
/// <item>While the lean or its goal is below <see cref="WalkingParameters.LowBodyHeight"/>, the feet stand at least
/// <see cref="WalkingParameters.LowStanceWidth"/> wide, stepping out before the body goes low and back in once it has
/// risen, and the goal's twist is not walked.</item>
/// <item>A goal's twist that is not renewed within the goal timeout is replaced by zero, so the body stops and the
/// feet settle home; its lean and stance width are kept.</item>
/// <item>When a goal is set on an idle planner, the planner first waits for the legs' commanded goals to arrive, then
/// takes over from where they put the feet. Feet held higher than <see cref="Motion.Sitting"/> has them are taken to be
/// in the air with the body on its belly, and step down to the ground; other feet stay grounded there.</item>
/// <item>Without a goal, swings in the air land, the body comes to rest and the planner turns idle, sending nothing
/// more until the next goal.</item>
/// <item>A foot the planner finds outside its leg's hard region when it takes over steps into it. Its targets until
/// then are sent as they are and flagged in <see cref="Status"/>, and it is logged to the console once. A foot that
/// leaves its hard region later, which only a bug causes, is treated the same.</item>
/// </list>
/// <see cref="Status"/> reports each tick.
/// </remarks>
public class TrackingMaydayMotionPlanner
    : MaydayMotionPlanner
{
    /// <summary>How often the planner ticks, and how far ahead each tick's targets arrive.</summary>
    public static readonly TimeSpan Tick = WalkingCore.SampleInterval;

    // Ticks after a stall are capped at this length, so one late tick does not move the body or a swing in one jump.
    static readonly TimeSpan LongestTick = 2 * Tick;

    readonly MaydayStructure _structure;
    readonly TimeProvider _timeProvider;
    readonly FatalErrorHandler _fatalErrorHandler;
    readonly ReachBudget _reachBudget;
    readonly WalkingParameters _parameters;
    readonly PostureMapLegReach _reach;
    // Loaded or built in the background from Start, or on the first tick with a goal, since a build takes seconds; a
    // robot that never walks never builds it. A tick with a goal waits for it, outside the lock.
    readonly Lazy<Task<LegRegions>> _regions;
    readonly RotationalSpeed _jointSpeedLimit;
    readonly TimeSpan _goalTimeout;

    // Guards the goal and the walking state, so a tick never overlaps another or a goal being set.
    readonly Lock _lock = new();
    Option<Timed<Motion>> _goal = None;
    DateTimeOffset _goalSetAt;

    // Null while idle: the next goal seeds a new state from the legs' commanded goals.
    WalkingState? _walking;

    // The legs whose last target was outside their hard region; none when the planner takes over.
    IReadOnlySet<MaydayLegId> _outsideHardRegion = new System.Collections.Generic.HashSet<MaydayLegId>();
    DateTimeOffset _lastTick;
    Transform _pose = Transform.Zero;
    volatile MaydayPlannerStatus _status = MaydayPlannerStatus.Idle;
    Task? _trackingTask;

    /// <param name="structure">The structure the planner moves.</param>
    /// <param name="timeProvider">The clock that paces the ticks and times the goals.</param>
    /// <param name="fatalErrorHandler">Receives errors that stop the ticks.</param>
    /// <param name="reachBudget">How far a goal's lean may go; goals beyond it are clamped.</param>
    /// <param name="parameters">How Mayday walks.</param>
    /// <param name="leftLegMap">The posture map built for a left leg, which the structure's legs look up in too.</param>
    /// <param name="regionsRepo">
    /// Where the legs' regions of <paramref name="leftLegMap"/> are saved: loaded from it when saved for the current
    /// build, else built and saved to it.
    /// </param>
    /// <param name="jointSpeedLimit">The fastest a joint may turn; swings are planned within it.</param>
    /// <param name="goalTimeout">How long a goal's twist lasts unless the goal is set again.</param>
    public TrackingMaydayMotionPlanner(
        MaydayStructure structure,
        TimeProvider timeProvider,
        FatalErrorHandler fatalErrorHandler,
        ReachBudget reachBudget,
        WalkingParameters parameters,
        LegPostureByPositionMap leftLegMap,
        LegRegionsRepo regionsRepo,
        RotationalSpeed jointSpeedLimit,
        TimeSpan goalTimeout)
    {
        _structure = structure;
        _timeProvider = timeProvider;
        _fatalErrorHandler = fatalErrorHandler;
        _parameters = parameters;
        _reach = new PostureMapLegReach(leftLegMap);
        _regions = new Lazy<Task<LegRegions>>(() => Task.Run(() => LegRegions.For(_reach, regionsRepo)));
        _jointSpeedLimit = jointSpeedLimit;
        _goalTimeout = goalTimeout;
        _reachBudget = reachBudget;
    }

    /// <summary>
    /// The motion the planner walks toward, as clamped to the reach budget: a goal whose lean is over budget has its
    /// rotation and shift scaled down along the same axis and direction, keeping its times, twist and stance radius,
    /// so the value read back may differ from the value set. A goal within budget reads back as the same instance.
    /// Setting a goal records when it was set, for the goal timeout, replaces <see cref="Plan"/> with one that holds
    /// it, clears <see cref="MaydayPlannerStatus.IsIdle"/> at once, clears <see cref="MaydayPlannerStatus.AppliedLean"/>
    /// if the planner has not taken over, as it takes over afresh, and writes a line to the console when the goal was
    /// clamped; setting <c>None</c> clears the goal and the plan, and the planner turns idle at once if it has not
    /// taken over yet, or else once the feet are down and the body at rest.
    /// </summary>
    public Option<Timed<Motion>> Goal
    {
        get
        {
            lock (_lock)
                return _goal;
        }
        set
        {
            lock (_lock)
            {
                _goal = value.Map(ClampToReachBudget);
                _goalSetAt = _timeProvider.GetUtcNow();
                Plan = _goal.Map(MotionPlan<Motion> (tg) => new LinearStepsMotionPlan<Motion>([tg]));
                if (_goal.IsSome)
                    _status = _status with
                    {
                        IsIdle = false,
                        AppliedLean = _walking is null ? Option<Transform>.None : _status.AppliedLean,
                    };
                else if (_walking is null)
                    _status = _status with { IsIdle = true, IsSeeding = false };
            }
        }
    }

    /// <summary>A plan holding <see cref="Goal"/>; none exactly when there is no goal.</summary>
    public Option<MotionPlan<Motion>> Plan { get; private set; } = None;

    /// <inheritdoc />
    public MaydayPlannerStatus Status => _status;

    /// <summary>
    /// Starts working out, in the background, where each leg can put its foot, which takes seconds, and ticks every
    /// <see cref="Tick"/> on a background loop until <paramref name="ct"/> is cancelled. The first tick with a goal
    /// waits until the legs' regions are worked out.
    /// </summary>
    public void Start(CancellationToken ct)
    {
        _ = _regions.Value;

        PeriodicScheduler periodicScheduler = new(_timeProvider, _fatalErrorHandler);
        _trackingTask = periodicScheduler.RunAsync(
            action: TickOnce,
            duration: Duration.FromSeconds(Tick.TotalSeconds),
            ct);
    }

    /// <summary>
    /// One tick: takes over from the legs' commanded goals if starting from idle, walks one step of time toward the
    /// goal, sends the tip targets arriving one <see cref="Tick"/> from now, and replaces <see cref="Status"/>. Does
    /// nothing while idle without a goal. The background loop calls it; tests call it directly on a planner that was
    /// not started, advancing a fake clock between calls.
    /// </summary>
    public void TickOnce()
    {
        if (_status.IsIdle && Goal.IsNone)
            return;

        // Outside the lock, so a goal can be set or cleared while the regions are still being worked out.
        var regions = _regions.Value.GetAwaiter().GetResult();

        lock (_lock)
        {
            // The goal was cleared while this tick waited for the regions, which made the planner idle.
            if (_walking is null && _goal.IsNone) return;

            var now = _timeProvider.GetUtcNow();
            var stopwatch = Stopwatch.StartNew();

            var dt = _walking is null ? Tick : TimeSinceLastTick(now);
            _walking ??= TakeOverOnceTheTipsArrived(now);
            if (_walking is null) return;

            _lastTick = now;

            var timedOut = _goal.Exists(g => IsTimedOut(g.Target, now));
            var walkingGoal = _goal.Map(g => new WalkingGoal(
                timedOut ? Twist.Zero : g.Target.Twist,
                g.Target.Lean,
                g.ArrivalTime - now,
                g.Target.StanceRadius));
            var result = WalkingCore.Next(
                _walking, walkingGoal, dt, _parameters, regions, _reach, _jointSpeedLimit);

            _structure.MoveTipsTo(new Timed<MaydayStructureSet<Xyz>>(now + Tick, now, result.ThoraxFrameTargets));
            LogFeetNewlyOutsideTheirHardRegion(result.Status);
            _pose = Advanced(_pose, result.Status.AchievedTwist, dt);
            _walking = result.Status.IsIdle ? null : result.State;
            _status = new MaydayPlannerStatus(
                IsIdle: result.Status.IsIdle,
                IsSeeding: false,
                CommandedTwist: _goal.Map(g => g.Target.Twist),
                AchievedTwist: result.Status.AchievedTwist,
                TwistClamped: result.Status.TwistClamped,
                TimedOut: timedOut,
                CommandedLean: _goal.Map(g => g.Target.Lean),
                AppliedLean: result.Status.AppliedLean,
                LeanHeld: result.Status.LeanHeld,
                CommandedStanceWidth: _goal.Map(g => g.Target.StanceRadius),
                AppliedStanceWidth: result.Status.AppliedStanceWidth,
                WidthClamped: result.Status.WidthClamped,
                BodySpeedFactor: result.Status.BodySpeedFactor,
                LimitedBy: result.Status.LimitingLeg.IsSome ? MaydayPlannerStatus.Limit.Reach : MaydayPlannerStatus.Limit.None,
                LimitingLeg: result.Status.LimitingLeg,
                Legs: result.Status.Legs,
                Pose: _pose,
                TickDuration: stopwatch.Elapsed,
                PostureLookups: result.Status.PostureLookups);
        }
    }

    TimeSpan TimeSinceLastTick(DateTimeOffset now) =>
        now - _lastTick < LongestTick ? now - _lastTick : LongestTick;

    bool IsTimedOut(Motion goal, DateTimeOffset now) => now - _goalSetAt > _goalTimeout && !IsZero(goal.Twist);

    // The state to walk on from, with the pose and the feet logged outside their regions reset; null, with the status
    // seeding, while the tips commanded before the planner took over are still on their way.
    WalkingState? TakeOverOnceTheTipsArrived(DateTimeOffset now)
    {
        var commandedTips = _structure.GetCommandedTipPositions();
        if (commandedTips.ArrivalTime > now)
        {
            _status = _status with { IsIdle = false, IsSeeding = true };
            return null;
        }

        _pose = Transform.Zero;
        _outsideHardRegion = new System.Collections.Generic.HashSet<MaydayLegId>();
        return Seed(commandedTips.Target, _structure.GetCommandedPostures().Target);
    }

    // Every foot grounded where its commanded tip is, seen on the ground under the lean that best fits the tips; the
    // body at rest. Tips that fit a body lower than sitting are in the air, so the body sits level on its belly and the
    // feet are held above the ground until they step down.
    static WalkingState Seed(MaydayStructureSet<Xyz> thoraxFrameTips, MaydayStructureSet<MaydayLegPosture> postures)
    {
        var fitted = LeanFit.Of(thoraxFrameTips);
        var lean = fitted.Xyz.Z < Motion.Sitting.Lean.Xyz.Z ? Motion.Sitting.Lean : fitted;
        var groundPositions = thoraxFrameTips.Map(tip => (lean + Transform.FromXyz(tip)).Xyz);
        return WalkingState.AllGrounded(groundPositions, postures, lean);
    }

    static bool IsZero(Twist twist) =>
        twist.Xyz.X.MetersPerSecond == 0 && twist.Xyz.Y.MetersPerSecond == 0 && twist.Rpy.Y.RadiansPerSecond == 0;

    // The pose after moving at the twist for dt, in the pose's own frame: x, y and yaw only.
    static Transform Advanced(Transform pose, Twist twist, TimeSpan dt) =>
        pose + new Transform(
            new Xyz(twist.Xyz.X * dt, twist.Xyz.Y * dt, Length.Zero),
            Q.FromRpy(new Rpy(Angle.Zero, Angle.Zero, twist.Rpy.Y * dt)));

    void LogFeetNewlyOutsideTheirHardRegion(CoreStatus status)
    {
        var outside = MaydayLegId.AllLegIds.Where(l => status.Legs[l].OutsideHardRegion).ToHashSet();
        var newlyOutside = outside.Except(_outsideHardRegion).ToList();
        if (newlyOutside.Count > 0)
            Console.WriteLine(
                $"Feet outside their hard region, stepping in where they can: {string.Join(", ", newlyOutside)}.");

        _outsideHardRegion = outside;
    }

    Timed<Motion> ClampToReachBudget(Timed<Motion> goal)
    {
        var clamp = _reachBudget.Clamp(goal.Target);
        if (!clamp.WasClamped)
            return goal;

        var requested = goal.Target.Lean;
        var clamped = clamp.Motion.Lean;
        Console.WriteLine(
            $"Lean goal over the reach budget ({clamp.Budget:F2}), clamped: "
            + $"rotation {requested.Q.Angle.Revolutions:F4} -> {clamped.Q.Angle.Revolutions:F4} rev, "
            + $"shift {(requested.Xyz - _reachBudget.Center).Length.Centimeters:F2} -> "
            + $"{(clamped.Xyz - _reachBudget.Center).Length.Centimeters:F2} cm.");

        return goal.Map(_ => clamp.Motion);
    }
}
