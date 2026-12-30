using LanguageExt;
using Mayday.Domain;
using Mayday.Domain.MotionPlanning;
using RobotDomain.Time;
using UnitsNet;
using Length = UnitsNet.Length;

namespace MaydayTests.Integration.Domain.MotionPlanning.Base;

/// <summary>
/// Stands a robot up and sits it down through its planner's goal, and waits until it is there. The planner must tick:
/// started, or ticked by the clock given here.
/// </summary>
internal sealed class SittingAndStanding(MaydayMotionPlanner planner, TimeProvider timeProvider)
{
    // Stepping out, 0.09 m at 0.02 m/s, stepping home, and working out the legs' regions take about 8 s in all.
    static readonly TimeSpan LongestMove = TimeSpan.FromSeconds(40);

    static readonly Length LeanReached = Length.FromMeters(0.001);
    static readonly Length StanceWidthReached = Length.FromMeters(0.001);

    /// <summary>
    /// Blocks until the body stands at <see cref="Motion.StandingStill"/> with every foot on its footprint. The goal
    /// stays set.
    /// </summary>
    /// <exception cref="TimeoutException">It does not get there within 40 s.</exception>
    internal void StandUp() => MoveTo(Motion.StandingStill);

    /// <summary>
    /// Blocks until the body stands at <see cref="Motion.StandingStill"/> with every foot on its footprint at
    /// <paramref name="stanceRadius"/>, stepping in place to get there. The goal stays set.
    /// </summary>
    /// <exception cref="TimeoutException">It does not get there within 40 s.</exception>
    internal void StepTo(Length stanceRadius) => MoveTo(Motion.StandingStill with { StanceRadius = stanceRadius });

    /// <summary>
    /// Blocks until the body sits at <see cref="Motion.Sitting"/>, then clears the goal and blocks until the planner is
    /// idle.
    /// </summary>
    /// <exception cref="TimeoutException">Either takes longer than 40 s.</exception>
    internal void SitDown()
    {
        MoveTo(Motion.Sitting);
        planner.Goal = Option<Timed<Motion>>.None;
        WaitUntil(status => status.IsIdle, "turn idle");
    }

    /// <summary>
    /// <see cref="SitDown"/>, writing a timeout to the console instead of throwing it, so it does not hide the failure of
    /// a test that sits the robot down in its cleanup.
    /// </summary>
    internal void TrySitDown()
    {
        try
        {
            SitDown();
        }
        catch (TimeoutException exception)
        {
            Console.WriteLine($"Sitting down failed: {exception.Message}");
        }
    }

    void MoveTo(Motion motion)
    {
        planner.Goal = timeProvider.ScheduleIn(motion, TimeSpan.Zero);
        WaitUntil(status => IsAt(motion, status),
            $"reach {motion.Lean.Xyz.Z.Meters:F2} m on its footprints at {StanceWidthAt(motion).Meters:F3} m");
    }

    static bool IsAt(Motion motion, MaydayPlannerStatus status) =>
        status.AppliedLean.Exists(lean => (lean.Xyz - motion.Lean.Xyz).Length <= LeanReached)
        && status.AppliedStanceWidth.Exists(width => (width - StanceWidthAt(motion)).Abs() <= StanceWidthReached
            && status.Legs.Exists(legs => MaydayLegId.AllLegIds.All(l =>
            legs[l].Phase == MaydayPlannerStatus.Phase.Grounded
            && (legs[l].GroundPosition - Stance.GetFootprintInGroundFrameFor(l, width)).Length
                <= WalkingParameters.Default.SettleTolerance)));

    // The planner widens the stance of a low body.
    static Length StanceWidthAt(Motion motion) =>
        motion.Lean.Xyz.Z < WalkingParameters.Default.LowBodyHeight
            ? UnitMath.Max(motion.StanceRadius, WalkingParameters.Default.LowStanceWidth)
            : motion.StanceRadius;

    void WaitUntil(Func<MaydayPlannerStatus, bool> condition, string outcome)
    {
        var start = timeProvider.GetTimestamp();
        while (!condition(planner.Status))
        {
            if (timeProvider.GetElapsedTime(start) > LongestMove)
                throw new TimeoutException($"The robot did not {outcome} within {LongestMove}: {planner.Status}.");
            Task.Delay(TrackingMaydayMotionPlanner.Tick, timeProvider).GetAwaiter().GetResult();
        }
    }
}
