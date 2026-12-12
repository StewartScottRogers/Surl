namespace Surl.Dpop;

/// <summary>What <see cref="DpopReplaySet.TryRemember" /> did.</summary>
public enum DpopReplayOutcome
{
    /// <summary>The <c>jti</c> was new and is now remembered.</summary>
    Remembered,

    /// <summary>The <c>jti</c> is already remembered and still live.</summary>
    AlreadySeen,

    /// <summary>The set holds its capacity of live entries; nothing was added and nothing was evicted.</summary>
    Full,
}
