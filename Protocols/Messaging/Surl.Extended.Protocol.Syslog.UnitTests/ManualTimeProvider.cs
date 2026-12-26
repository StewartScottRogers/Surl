namespace Surl.Extended.Protocol.Syslog;

/// <summary>A clock whose timers fire only when the test fires them.</summary>
internal sealed class ManualTimeProvider : TimeProvider
{
    private readonly List<Action> timers = [];

    public override ITimer CreateTimer(TimerCallback callback, object? state, TimeSpan dueTime, TimeSpan period)
    {
        timers.Add(() => callback(state));
        return new IdleTimer();
    }

    /// <summary>Fires every timer made so far.</summary>
    public void FireAll() => timers.ToList().ForEach(fire => fire());

    private sealed class IdleTimer : ITimer
    {
        public bool Change(TimeSpan dueTime, TimeSpan period) => true;

        public void Dispose()
        {
        }

        public ValueTask DisposeAsync() => ValueTask.CompletedTask;
    }
}
