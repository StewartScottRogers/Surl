namespace Surl.WebSocketSubprotocol.GraphqlTransportWs;

/// <summary>
/// A hand-written <see cref="TimeProvider"/> whose timers fire only when a test calls <see cref="Advance"/>.
/// </summary>
internal sealed class ManualClock : TimeProvider
{
    private readonly List<ManualTimer> timers = [];
    private TimeSpan elapsed;

    public int ActiveTimerCount => timers.Count;

    public override ITimer CreateTimer(TimerCallback callback, object? state, TimeSpan dueTime, TimeSpan period)
    {
        var timer = new ManualTimer(this, callback, state, elapsed + dueTime);
        timers.Add(timer);

        return timer;
    }

    // Moves the clock on and fires, once, every live timer that falls due.
    public void Advance(TimeSpan by)
    {
        elapsed += by;
        foreach (var timer in timers.Where(timer => timer.DueAt <= elapsed).ToArray())
        {
            timer.Fire();
        }
    }

    private sealed class ManualTimer(ManualClock owner, TimerCallback callback, object? state, TimeSpan dueAt) : ITimer
    {
        public TimeSpan DueAt { get; } = dueAt;

        public void Fire() => callback(state);

        public bool Change(TimeSpan dueTime, TimeSpan period) => throw new NotSupportedException();

        public void Dispose() => owner.timers.Remove(this);

        public ValueTask DisposeAsync()
        {
            Dispose();

            return ValueTask.CompletedTask;
        }
    }
}
