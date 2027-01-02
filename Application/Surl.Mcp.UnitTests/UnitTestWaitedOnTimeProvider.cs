using System.Threading.Channels;

namespace Surl.Mcp;

/// <summary>A clock on which a time limit passes when the test says so, once something is waiting on it.</summary>
internal sealed class UnitTestWaitedOnTimeProvider : TimeProvider
{
    private readonly Channel<UnitTestTimer> timers = Channel.CreateUnbounded<UnitTestTimer>();

    public override ITimer CreateTimer(TimerCallback callback, object? state, TimeSpan dueTime, TimeSpan period)
    {
        var timer = new UnitTestTimer(callback, state, dueTime);
        timers.Writer.TryWrite(timer);
        return timer;
    }

    // Fires the oldest timer of this length that is still wanted, waiting for one to be made.
    public async Task AdvanceWhenWaitedOnAsync(TimeSpan dueTime)
    {
        while (true)
        {
            var timer = await timers.Reader.ReadAsync().AsTask().WaitAsync(TimeSpan.FromSeconds(30));
            if (timer.DueTime == dueTime && !timer.Disposed)
            {
                timer.Fire();
                return;
            }
        }
    }

    private sealed class UnitTestTimer(TimerCallback callback, object? state, TimeSpan dueTime) : ITimer
    {
        public TimeSpan DueTime { get; } = dueTime;

        public bool Disposed { get; private set; }

        public void Fire() => callback(state);

        public bool Change(TimeSpan dueTime, TimeSpan period) => true;

        public void Dispose() => Disposed = true;

        public ValueTask DisposeAsync()
        {
            Dispose();
            return ValueTask.CompletedTask;
        }
    }
}
