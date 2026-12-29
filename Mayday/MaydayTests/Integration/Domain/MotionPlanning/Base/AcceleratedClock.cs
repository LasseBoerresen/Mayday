namespace MaydayTests.Integration.Domain.MotionPlanning.Base;

/// <summary>
/// The real clock, running <paramref name="speed"/> times as fast: time passes by itself and waits really wait, only
/// shorter, so loops on threads of their own run beside each other as on the robot. Use it where that matters; a
/// <see cref="SimulatedClock"/> takes no time and is the same on every run. A loop must still fit its work in a period
/// <paramref name="speed"/> times shorter.
/// </summary>
internal sealed class AcceleratedClock(double speed) : TimeProvider
{
    readonly DateTimeOffset _start = System.GetUtcNow();
    readonly long _startTimestamp = System.GetTimestamp();

    /// <inheritdoc />
    public override DateTimeOffset GetUtcNow() => _start + Elapsed;

    /// <inheritdoc />
    public override long TimestampFrequency => TimeSpan.TicksPerSecond;

    /// <inheritdoc />
    public override long GetTimestamp() => Elapsed.Ticks;

    /// <inheritdoc />
    public override ITimer CreateTimer(TimerCallback callback, object? state, TimeSpan dueTime, TimeSpan period) =>
        System.CreateTimer(callback, state, Shortened(dueTime), Shortened(period));

    TimeSpan Elapsed => System.GetElapsedTime(_startTimestamp) * speed;

    TimeSpan Shortened(TimeSpan duration) => duration == Timeout.InfiniteTimeSpan ? duration : duration / speed;
}
