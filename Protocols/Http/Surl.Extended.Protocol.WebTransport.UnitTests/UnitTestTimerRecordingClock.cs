using System.Collections.Concurrent;

namespace Surl.Extended.Protocol.WebTransport;

/// <summary>
/// A <see cref="ManualTimeProvider"/> that also records how long each timer it creates was set for, so a
/// test can wait until a timeout is being timed before it moves the clock past it.
/// </summary>
internal sealed class UnitTestTimerRecordingClock : TimeProvider, IMovableClock
{
    private readonly ConcurrentQueue<TimeSpan> timersSetFor = [];

    /// <summary>The clock the timers run on.</summary>
    public ManualTimeProvider Manual { get; } = new(new DateTimeOffset(2026, 11, 28, 12, 0, 0, TimeSpan.Zero));

    /// <summary>Whether a timer was created that was set for <paramref name="dueTime"/>.</summary>
    public bool HasTimerSetFor(TimeSpan dueTime) => timersSetFor.Contains(dueTime);

    public override DateTimeOffset GetUtcNow() => Manual.GetUtcNow();

    public override ITimer CreateTimer(TimerCallback callback, object? state, TimeSpan dueTime, TimeSpan period)
    {
        var timer = Manual.CreateTimer(callback, state, dueTime, period);
        timersSetFor.Enqueue(dueTime);
        return timer;
    }

    public void Advance(TimeSpan by) => Manual.Advance(by);
}
