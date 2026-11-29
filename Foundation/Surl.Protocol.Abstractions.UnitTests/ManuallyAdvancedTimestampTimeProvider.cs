namespace Surl.Protocol.Abstractions;

/// <summary>
/// A <see cref="TimeProvider"/> whose timestamp moves only when a test advances it, so a test
/// can say how much time has elapsed since a timestamp. It has no timers: creating one throws,
/// rather than giving a system timer that would not move with the timestamp.
/// </summary>
internal sealed class ManuallyAdvancedTimestampTimeProvider : TimeProvider
{
    private long timestamp = 5000;

    public override long TimestampFrequency => 1000;

    public override long GetTimestamp() => Volatile.Read(ref timestamp);

    public override ITimer CreateTimer(TimerCallback callback, object? state, TimeSpan dueTime, TimeSpan period) =>
        throw new NotSupportedException("This clock has no timers.");

    public void Advance(TimeSpan elapsed) =>
        Interlocked.Add(ref timestamp, (long)(elapsed.TotalSeconds * TimestampFrequency));
}
