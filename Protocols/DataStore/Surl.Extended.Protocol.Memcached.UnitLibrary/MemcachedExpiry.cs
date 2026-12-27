namespace Surl.Extended.Protocol.Memcached;

/// <summary>What an <c>exptime</c> or a <c>flush_all</c> delay means (ADR-0234 decision 3).</summary>
internal static class MemcachedExpiry
{
    /// <summary>The largest <c>exptime</c> that counts seconds from now; a larger one is a Unix time.</summary>
    private const int LargestRelativeSeconds = 2_592_000;

    /// <summary>
    /// The deadline of <paramref name="expTime"/> read at <paramref name="now"/>: none for 0, a
    /// passed one below 0.
    /// </summary>
    public static DateTimeOffset? DeadlineOf(int expTime, DateTimeOffset now) => expTime switch
    {
        0 => null,
        < 0 => DateTimeOffset.MinValue,
        <= LargestRelativeSeconds => now.AddSeconds(expTime),
        _ => DateTimeOffset.FromUnixTimeSeconds(expTime),
    };
}
