namespace Surl.Protocol.Http;

/// <summary>
/// The delay a head-timeout timer is started with, as <c>Surl.HttpMessage</c>'s
/// <c>HttpConnectionReader</c> starts its own: a timer cannot wait longer than
/// <see cref="uint.MaxValue"/> - 1 milliseconds (about 49.7 days), so a head timeout, or what is
/// left of one, past that never fires in practice and is treated as none.
/// </summary>
internal static class HeadTimeoutDelay
{
    private static readonly TimeSpan MaxTimerDelay = TimeSpan.FromMilliseconds(uint.MaxValue - 1.0);

    /// <summary>
    /// The timer delay for <paramref name="headTime"/>.
    /// </summary>
    /// <param name="headTime">The head timeout or what is left of it, <see cref="Timeout.InfiniteTimeSpan"/> for none.</param>
    /// <returns><paramref name="headTime"/>, or <see cref="Timeout.InfiniteTimeSpan"/> when it is longer than a timer can wait.</returns>
    public static TimeSpan For(TimeSpan headTime) =>
        headTime > MaxTimerDelay ? Timeout.InfiniteTimeSpan : headTime;
}
