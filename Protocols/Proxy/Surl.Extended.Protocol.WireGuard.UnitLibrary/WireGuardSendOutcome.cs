namespace Surl.Extended.Protocol.WireGuard;

/// <summary>How the peer answered a request to send one packet to a client.</summary>
public enum WireGuardSendOutcome
{
    /// <summary>The packet was sealed and sent on the flow of the client's last authenticated datagram.</summary>
    Sent = 0,

    /// <summary>The client has no confirmed session, or its newest is past <c>REJECT_AFTER_TIME</c>.</summary>
    NoSession,

    /// <summary>The session has sent <c>REJECT_AFTER_MESSAGES</c> messages and may send no more.</summary>
    CounterExhausted,

    /// <summary>A <c>drop</c> fault rule matched the packet, so it was discarded after it took its counter and before it was sent.</summary>
    DroppedByFault,
}
