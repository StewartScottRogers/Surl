namespace Surl.Conformance;

/// <summary>
/// A clock whose date and time never move, so what a store lists (a date, a time left) is the same whenever it is
/// read. Its timers and timestamps are the system's.
/// </summary>
internal sealed class StandInFrozenClockTimeProvider : TimeProvider
{
    private readonly DateTimeOffset instant = DateTimeOffset.UtcNow;

    /// <inheritdoc />
    public override DateTimeOffset GetUtcNow() => instant;
}
