namespace Surl.WebSocketSubprotocol.Stomp;

/// <summary>
/// A hand-written <see cref="TimeProvider"/> whose timers fire only when a test calls <see cref="Advance"/>; a periodic timer
/// fires once for each period that has passed, and <see cref="ITimer.Change"/> moves a timer's next firing.
/// </summary>
internal sealed class ManualClock : TimeProvider
{
    private readonly List<ManualTimer> timers = [];
    private TimeSpan elapsed;

    public int ActiveTimerCount => timers.Count;

    public override ITimer CreateTimer(TimerCallback callback, object? state, TimeSpan dueTime, TimeSpan period)
    {
        var timer = new ManualTimer(this, callback, state);
        timer.Change(dueTime, period);
        timers.Add(timer);

        return timer;
    }

    // Moves the clock on, firing each live timer once for every time it falls due on the way.
    public void Advance(TimeSpan by)
    {
        var target = elapsed + by;
        while (timers.Where(timer => timer.DueAt <= target).MinBy(timer => timer.DueAt) is { } next)
        {
            elapsed = next.DueAt;
            next.Fire();
        }

        elapsed = target;
    }

    private sealed class ManualTimer(ManualClock owner, TimerCallback callback, object? state) : ITimer
    {
        private TimeSpan period;

        public TimeSpan DueAt { get; private set; } = TimeSpan.MaxValue;

        public void Fire()
        {
            DueAt = period == Timeout.InfiniteTimeSpan ? TimeSpan.MaxValue : DueAt + period;
            callback(state);
        }

        public bool Change(TimeSpan dueTime, TimeSpan newPeriod)
        {
            DueAt = dueTime == Timeout.InfiniteTimeSpan ? TimeSpan.MaxValue : owner.elapsed + dueTime;
            period = newPeriod;

            return true;
        }

        public void Dispose() => owner.timers.Remove(this);

        public ValueTask DisposeAsync()
        {
            Dispose();

            return ValueTask.CompletedTask;
        }
    }
}
