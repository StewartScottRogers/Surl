namespace Surl.TunnelIp;

/// <summary>What <see cref="TunnelEndpoint.Receive"/> did with a packet.</summary>
public enum TunnelReceiveOutcome
{
    /// <summary>The bytes are not an acceptable IPv4 packet; nothing was sent. <see cref="TunnelReceiveResult.Ipv4Outcome"/> says why.</summary>
    Ipv4Rejected,

    /// <summary>The bytes are a version 6 packet the endpoint does not accept (truncated, a payload length beyond the bytes, a fragment header or another extension header); nothing was sent. <see cref="TunnelReceiveResult.Ipv6Outcome"/> says why.</summary>
    Ipv6Rejected,

    /// <summary>The packet is not addressed to the endpoint's address; nothing was sent.</summary>
    NotForThisEndpoint,

    /// <summary>An echo request; the echo reply was sent.</summary>
    EchoReplied,

    /// <summary>An ICMP message that gets no answer: not an echo request, or truncated, or with a wrong checksum.</summary>
    IcmpIgnored,

    /// <summary>A UDP datagram for a port nobody serves; the ICMP port-unreachable was sent.</summary>
    UdpPortUnreachableSent,

    /// <summary>A UDP datagram for a served port; it opened a flow or reached the flow of its sender (BL-2790). Nothing was sent.</summary>
    UdpDelivered,

    /// <summary>A UDP datagram for a served port that was dropped without an answer: the flow's inbox or the listener's accept queue is full, the flow table is full, or the datagram is for a port a flow moved to by another peer or the listen port of a flow that moved. Nothing was sent.</summary>
    UdpDropped,

    /// <summary>A malformed UDP datagram; nothing was sent.</summary>
    UdpRejected,

    /// <summary>A protocol the endpoint does not speak; nothing was sent.</summary>
    ProtocolNotSupported,

    /// <summary>A TCP segment that is truncated, has a bad data offset or a malformed option; nothing was sent.</summary>
    TcpSegmentMalformed,

    /// <summary>A TCP segment whose checksum is wrong; nothing was sent.</summary>
    TcpBadChecksum,

    /// <summary>A SYN to a listened port; the SYN-ACK was sent and the connection waits for the final ACK.</summary>
    TcpSynAckSent,

    /// <summary>The final ACK of a handshake; the connection was handed to the listener's accept (data it carried was queued).</summary>
    TcpConnectionEstablished,

    /// <summary>A segment of a connection that was acted on: an acknowledgement taken in, data queued, a FIN or a window update.</summary>
    TcpSegmentAccepted,

    /// <summary>Data or a FIN that starts after the next expected byte; the part inside the receive window is held until the gap fills, and the last acknowledgement was repeated.</summary>
    TcpOutOfOrderQueued,

    /// <summary>A segment outside the receive window, or one that acknowledges bytes never sent; it was dropped and the last acknowledgement repeated, or in a handshake nothing was sent.</summary>
    TcpOutsideWindowDropped,

    /// <summary>A SYN in an open connection, or a reset that is in the window but not exactly next; only an acknowledgement was sent (RFC 5961).</summary>
    TcpChallengeAckSent,

    /// <summary>A reset that the connection accepted; it is gone and its reads and writes throw.</summary>
    TcpConnectionReset,

    /// <summary>A reset was sent: for a segment to a port nobody listens on or to no connection, or for a handshake that went wrong.</summary>
    TcpResetSent,

    /// <summary>A segment that is ignored with nothing sent: a reset to no connection, a segment without ACK, or one for a connection in TIME-WAIT.</summary>
    TcpDropped,

    /// <summary>A SYN dropped because the endpoint tracks as many connections as its limit; the client's retransmission tries again.</summary>
    TcpConnectionLimitReached,
}
