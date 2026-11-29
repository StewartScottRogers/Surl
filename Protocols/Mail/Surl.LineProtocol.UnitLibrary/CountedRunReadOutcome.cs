namespace Surl.LineProtocol;

/// <summary>
/// How <see cref="CrlfLineReader.ReadCountedRunUnderLineClockAsync"/> ended.
/// </summary>
public enum CountedRunReadOutcome
{
    /// <summary>
    /// Every byte of the run was copied.
    /// </summary>
    RunRead,

    /// <summary>
    /// The peer closed the connection before the whole run arrived; what had arrived was copied.
    /// </summary>
    Closed,

    /// <summary>
    /// The line clock ran out while more of the run was awaited; what had arrived was copied.
    /// </summary>
    HeadTimedOut,
}
