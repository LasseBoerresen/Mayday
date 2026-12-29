using LanguageExt;
using Mayday.Domain.MotionPlanning;
using RobotDomain.Motion;
using RobotDomain.Time;

namespace MaydayTests.Integration.Domain.MotionPlanning.Base;

/// <summary>
/// The planner, ticked by the simulated clock from when it is started, instead of by its own loop.
/// </summary>
internal sealed class PlannerTickedByTheClock(TrackingMaydayMotionPlanner planner, SimulatedClock clock) : MaydayMotionPlanner
{
    public void Start(CancellationToken ct) => clock.Ticked += planner.TickOnce;

    public Option<Timed<Motion>> Goal
    {
        get => planner.Goal;
        set => planner.Goal = value;
    }

    public Option<MotionPlan<Motion>> Plan => planner.Plan;

    public MaydayPlannerStatus Status => planner.Status;
}
