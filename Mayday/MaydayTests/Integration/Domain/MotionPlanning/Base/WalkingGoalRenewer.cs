using Mayday.Domain.MotionPlanning;
using Microsoft.Extensions.Time.Testing;
using RobotDomain.Time;

namespace MaydayTests.Integration.Domain.MotionPlanning.Base;

/// <summary>
/// Drives a planner that was not started, tick by tick under a fake clock, as its loop would: each tick advances the
/// clock by <see cref="TrackingMaydayMotionPlanner.Tick"/> and calls <see cref="TrackingMaydayMotionPlanner.TickOnce"/>.
/// While walking, it sets the goal again before every tick, well within the goal timeout, as a caller that keeps
/// confirming its goal does.
/// </summary>
internal sealed class WalkingGoalRenewer(TrackingMaydayMotionPlanner planner, FakeTimeProvider clock)
{
    /// <summary>
    /// Ticks for <paramref name="duration"/>, setting <paramref name="motion"/> as the goal, arriving one tick later,
    /// before every tick, and calling <paramref name="afterTick"/> after it.
    /// </summary>
    internal void WalkFor(Motion motion, TimeSpan duration, Action? afterTick = null) =>
        Repeat(duration, () => planner.Goal = clock.ScheduleIn(motion, TrackingMaydayMotionPlanner.Tick), afterTick);

    /// <summary>
    /// Ticks for <paramref name="duration"/> without touching the goal, calling <paramref name="afterTick"/> after each
    /// tick.
    /// </summary>
    internal void TickFor(TimeSpan duration, Action? afterTick = null) => Repeat(duration, () => { }, afterTick);

    void Repeat(TimeSpan duration, Action beforeTick, Action? afterTick)
    {
        for (var elapsed = TimeSpan.Zero; elapsed < duration; elapsed += TrackingMaydayMotionPlanner.Tick)
        {
            beforeTick();
            clock.Advance(TrackingMaydayMotionPlanner.Tick);
            planner.TickOnce();
            afterTick?.Invoke();
        }
    }
}
