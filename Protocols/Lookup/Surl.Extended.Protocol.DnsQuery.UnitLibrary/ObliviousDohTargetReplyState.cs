namespace Surl.Extended.Protocol.DnsQuery;

/// <summary>How far an Oblivious DoH proxy has got in reading a target's answer.</summary>
public enum ObliviousDohTargetReplyState
{
    /// <summary>More bytes are needed.</summary>
    NeedsMore = 0,

    /// <summary>The answer is whole.</summary>
    Complete,

    /// <summary>The answer cannot be read: malformed, interim, chunked, too large, or cut short.</summary>
    Unreadable,
}
