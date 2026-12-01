using LanguageExt;
using RobotDomain.Geometry;
using RobotDomain.Motion;
using RobotDomain.Structures;
using RobotDomain.Time;
using Duration = UnitsNet.Duration;

namespace Mayday.Domain.MotionPlanning;

/// <summary>
/// Periodically applies the current target of a motion plan to a Mayday structure. Goals set through
/// <see cref="Goal"/> are kept within its <see cref="ReachBudget"/>, so every leg can reach its footprint at the
/// stance radius and twist the budget was measured for (<see cref="ReachBudget.Measured"/>: those of
/// <see cref="Motion.StandingStill"/>). The clamp keeps a goal's stance radius and twist, so for other values it
/// guarantees no reach.
/// </summary>
/// <remarks>
/// The current implementation tracks thorax lean. Motion plans are sampled at
/// a fixed interval; movements that require nonlinear actuator subgoals are
/// not yet split into intermediate steps.
/// </remarks>
public class TrackingMaydayMotionPlanner
    : MaydayMotionPlanner
{
    /// <summary>
    /// The motion the planner tracks, as clamped to the reach budget: a goal whose lean is over budget has its
    /// rotation and shift scaled down along the same axis and direction, keeping its times, twist and stance radius,
    /// so the value read back may differ from the value set. A goal within budget reads back as the same instance.
    /// Setting a goal replaces <see cref="Plan"/> with one that tracks it, and writes a line to the console when the
    /// goal was clamped; setting <c>None</c> clears both.
    /// </summary>
    public Option<Timed<Motion>> Goal
    {
        get;
        set
        {
            field = value.Map(ClampToReachBudget);
            
            // TODO make better steps than just the single goal value. Start at
            //   current state, and split in duration steps. 
            Plan = field.Map(MotionPlan<Motion> (tg) => new LinearStepsMotionPlan<Motion>([tg]));
        }
    } = Option<Timed<Motion>>.None;

    public Option<MotionPlan<Motion>> Plan { get; private set; } = Option<MotionPlan<Motion>>.None;
    
    protected readonly MaydayStructure Structure;
    readonly TimeProvider _timeProvider;
    readonly FatalErrorHandler _fatalErrorHandler;
    readonly ReachBudget _reachBudget;
    Task? _trackingTask;
    readonly Duration Period = Duration.FromSeconds(0.2);

    /// <param name="structure">The structure the planner moves.</param>
    /// <param name="timeProvider">The clock that paces tracking and samples the plan.</param>
    /// <param name="fatalErrorHandler">Receives errors that stop tracking.</param>
    /// <param name="reachBudget">How far a goal's lean may go; goals beyond it are clamped.</param>
    public TrackingMaydayMotionPlanner(
        MaydayStructure structure, 
        TimeProvider timeProvider,
        FatalErrorHandler fatalErrorHandler,
        ReachBudget reachBudget)
    {
        Structure = structure;
        _timeProvider = timeProvider;
        _fatalErrorHandler = fatalErrorHandler;
        _reachBudget = reachBudget;
    }
    
    public void Start(CancellationToken ct)
    {
        Action trackingAction = () => Plan.IfSome(TrackGoalOnce);

        PeriodicScheduler periodicScheduler = new(_timeProvider, _fatalErrorHandler);
        _trackingTask = periodicScheduler.RunAsync(
                action: trackingAction, 
                duration: Period, 
                ct);
    }

    public MaydayStructureSet<MaydayLegPosture> GetPostures() => Structure.GetPostures();

    public MaydayLegPosture GetPostureOf(MaydayLegId legId) => Structure.GetPostureOf(legId);
    
    public virtual void MoveTipPositions(Timed<MaydayStructureSet<Xyz>> tipDeltasTimed)
    {
        throw new NotSupportedException(
            "This tracking motion planner does not support moving tip positions.");
    }

    public void SetTipPositionsForLegs(Timed<MaydayStructureSet<Xyz>> tipPositionsTimed)
    {
        Structure.MoveTipsTo(tipPositionsTimed);
    }

    public MaydayLegPosture GetPosture(MaydayLegId legId) => Structure.GetPostureOf(legId);

    public void SetPosture(Timed<MaydayStructurePosture> postureTimed) => Structure.SetPosture(postureTimed);
    
    public void SetPosture(Timed<MaydayLegPosture> postureTimed) 
        => SetPosture(postureTimed.Map(MaydayStructurePosture.FromSingle));

    public MaydayStructureSet<Xyz> GetPositionsOf(LinkName linkName) => Structure.GetPositionsOf(linkName);

    public Xyz GetPositionOf(LinkName linkName, MaydayLegId legId) => Structure.GetPositionOf(linkName, legId);

    public MaydayStructureSet<Q> GetOrientationsOf(LinkName linkName) => Structure.GetOrientationsOf(linkName);
    
    public MaydayStructureSet<Transform> GetTransformsOf(LinkName linkName) => Structure.GetTransformsOf(linkName);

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

    void TrackGoalOnce(MotionPlan<Motion> goalMotionTimed)
    {
        // TODO actually split up the movement, so the structure does not just 
        //  receive the final goal, because the different actuators should not
        //  move there at the same pace, it depends on the non-linearity of the
        //  leg pose versus the goal thorax pose.  
    
        // Note: To start with, only the thorax lean is tracked, because the
        // other movement components require stepping.
        // Console.WriteLine("MoveThoraxTo: " + goalMotionTimed.Target.Lean.Xyz);

        Structure.SetStance(goalMotionTimed.At(_timeProvider.GetUtcNow()));
    }
}