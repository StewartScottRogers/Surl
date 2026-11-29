namespace Surl.Extended.Protocol.Grpc;

/// <summary>
/// A clock that moves only when a test calls <see cref="Advance"/>: its timestamp and its timers
/// move together, and a timer that falls due fires on the caller's thread.
/// </summary>
internal sealed class ManuallyAdvancedTimeProvider : TimeProvider
{
    private readonly Lock gate = new();
    private readonly List<ManualTimer> timers = [];
    private TimeSpan elapsed;

    /// <summary>How many timers are waiting to fall due.</summary>
    public int PendingTimerCount
    {
        get
        {
            lock (gate)
            {
                return timers.Count(timer => timer.DueAt is not null);
            }
        }
    }

    /// <summary>One timestamp tick is one <see cref="TimeSpan"/> tick of this clock.</summary>
    public override long TimestampFrequency => TimeSpan.TicksPerSecond;

    /// <summary>The timestamp moves only with <see cref="Advance"/>, as the timers do.</summary>
    public override long GetTimestamp()
    {
        lock (gate)
        {
            return elapsed.Ticks;
        }
    }

    public override ITimer CreateTimer(TimerCallback callback, object? state, TimeSpan dueTime, TimeSpan period)
    {
        var timer = new ManualTimer(this, callback, state);
        lock (gate)
        {
            timer.Change(dueTime, period);
            timers.Add(timer);
        }

        return timer;
    }

    /// <summary>Moves the clock on by <paramref name="duration"/> and fires the timers now due.</summary>
    public void Advance(TimeSpan duration)
    {
        List<ManualTimer> due;
        lock (gate)
        {
            elapsed += duration;
            due = timers.Where(timer => timer.DueAt <= elapsed).ToList();
            foreach (var timer in due)
            {
                timer.DueAt = null;
            }
        }

        foreach (var timer in due)
        {
            timer.Fire();
        }
    }

    private sealed class ManualTimer(ManuallyAdvancedTimeProvider owner, TimerCallback callback, object? state) : ITimer
    {
        /// <summary>The clock's elapsed time the timer is next due at; read and written only under the owner's lock.</summary>
        public TimeSpan? DueAt { get; set; }

        public bool Change(TimeSpan dueTime, TimeSpan period)
        {
            lock (owner.gate)
            {
                DueAt = dueTime == Timeout.InfiniteTimeSpan ? null : owner.elapsed + dueTime;
            }

            return true;
        }

        public void Fire() => callback(state);

        public void Dispose()
        {
            lock (owner.gate)
            {
                owner.timers.Remove(this);
            }
        }

        public ValueTask DisposeAsync()
        {
            Dispose();

            return ValueTask.CompletedTask;
        }
    }
}
