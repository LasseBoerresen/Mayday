using Mayday.Domain.MotionPlanning;

namespace MaydayTests.Integration.Domain.MotionPlanning.Base;

/// <summary>
/// A clock on which waiting takes no real time: a <c>Task.Delay</c> on it runs the simulation up to the end of the
/// delay, on the thread that waits, and is over when it returns. The time moves only then and in <see cref="RunFor"/>,
/// so blocking code such as a stand-up runs through its waits at once, with every tick at the same time on every run.
/// Waiting in a <see cref="Ticked"/> handler runs the simulation on from there before the handler returns. Safe to use
/// from several threads, one at a time.
/// </summary>
/// <remarks>
/// A <c>PeriodicScheduler</c> does not wait through a timer, so its loop stands still until another thread runs the
/// simulation. Subscribe a planner's <see cref="TrackingMaydayMotionPlanner.TickOnce"/> to <see cref="Ticked"/>
/// instead of starting the planner.
/// </remarks>
internal sealed class SimulatedClock : TimeProvider
{
    // Only guards against code that waits for something that never happens; no test simulates nearly this long.
    static readonly TimeSpan LongestSimulation = TimeSpan.FromMinutes(5);

    static readonly DateTimeOffset Start = new(2000, 1, 1, 0, 0, 0, TimeSpan.Zero);

    readonly Lock _running = new();
    // Read without the lock: a tick may hold it while another thread, holding a lock the tick needs, reads the time.
    long _elapsedTicks;
    TimeSpan _nextTick = TrackingMaydayMotionPlanner.Tick;

    /// <summary>
    /// Raised every <see cref="TrackingMaydayMotionPlanner.Tick"/> of simulated time, once the clock shows that time.
    /// </summary>
    internal event Action? Ticked;

    TimeSpan Elapsed
    {
        get => TimeSpan.FromTicks(Volatile.Read(ref _elapsedTicks));
        set => Volatile.Write(ref _elapsedTicks, value.Ticks);
    }

    /// <inheritdoc />
    public override DateTimeOffset GetUtcNow() => Start + Elapsed;

    /// <inheritdoc />
    public override long TimestampFrequency => TimeSpan.TicksPerSecond;

    /// <inheritdoc />
    public override long GetTimestamp() => Elapsed.Ticks;

    /// <summary>Runs the simulation for <paramref name="duration"/>, raising <see cref="Ticked"/> at every tick in it.</summary>
    /// <exception cref="InvalidOperationException">The simulation ran past five simulated minutes in all.</exception>
    internal void RunFor(TimeSpan duration)
    {
        lock (_running)
        {
            var end = Elapsed + duration;
            if (end > LongestSimulation)
                throw new InvalidOperationException($"The simulation ran past {LongestSimulation} of simulated time.");

            while (_nextTick <= end)
            {
                Elapsed = _nextTick;
                _nextTick += TrackingMaydayMotionPlanner.Tick;
                Ticked?.Invoke();
            }

            // A handler that waited may have run the simulation past the end already.
            if (Elapsed < end)
                Elapsed = end;
        }
    }

    /// <summary>
    /// Runs the simulation for <paramref name="dueTime"/>, then calls <paramref name="callback"/>, before returning.
    /// </summary>
    /// <exception cref="NotSupportedException">The timer repeats, or has no due time.</exception>
    public override ITimer CreateTimer(TimerCallback callback, object? state, TimeSpan dueTime, TimeSpan period)
    {
        if (period != Timeout.InfiniteTimeSpan || dueTime == Timeout.InfiniteTimeSpan)
            throw new NotSupportedException("The simulated clock only runs timers that fire once.");

        RunFor(dueTime);
        callback(state);
        return new FiredTimer();
    }

    sealed class FiredTimer : ITimer
    {
        public bool Change(TimeSpan dueTime, TimeSpan period) => false;

        public void Dispose()
        {
        }

        public ValueTask DisposeAsync() => ValueTask.CompletedTask;
    }
}
