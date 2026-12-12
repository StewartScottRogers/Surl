namespace Surl.Extended.Protocol.WireGuard;

/// <summary>How the peer judged one datagram that might be a type 4 transport data message.</summary>
public enum WireGuardTransportOutcome
{
    /// <summary>The message opened and its packet was handed to the packet sink.</summary>
    Delivered = 0,

    /// <summary>The message opened and held no packet: a keepalive. It confirmed the session's key and was not handed on.</summary>
    KeepaliveReceived,

    /// <summary>The datagram is shorter than 32 bytes, is not type 4, or one of its reserved bytes is not zero.</summary>
    NotTransportData,

    /// <summary>No session has the receiver index, or the session is past <c>REJECT_AFTER_TIME</c> and was dropped.</summary>
    UnknownSession,

    /// <summary>The message did not authenticate under the session's receive key.</summary>
    BadTag,

    /// <summary>The counter was already taken, fell out of the replay window or is at or past <c>REJECT_AFTER_MESSAGES</c>.</summary>
    CounterRefused,

    /// <summary>A <c>drop</c> fault rule matched the datagram, so it was discarded before it was opened.</summary>
    DroppedByFault,
}
