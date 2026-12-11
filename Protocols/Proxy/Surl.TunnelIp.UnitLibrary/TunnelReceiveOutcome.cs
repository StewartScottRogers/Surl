namespace Surl.TunnelIp;

/// <summary>What <see cref="TunnelEndpoint.Receive"/> did with a packet.</summary>
public enum TunnelReceiveOutcome
{
    /// <summary>The bytes are not an acceptable IPv4 packet; nothing was sent. <see cref="TunnelReceiveResult.Ipv4Outcome"/> says why.</summary>
    Ipv4Rejected,

    /// <summary>The packet is not addressed to the endpoint's address; nothing was sent.</summary>
    NotForThisEndpoint,

    /// <summary>An echo request; the echo reply was sent.</summary>
    EchoReplied,

    /// <summary>An ICMP message that gets no answer: not an echo request, or truncated, or with a wrong checksum.</summary>
    IcmpIgnored,

    /// <summary>A UDP datagram for a port nobody serves; the ICMP port-unreachable was sent.</summary>
    UdpPortUnreachableSent,

    /// <summary>A malformed UDP datagram; nothing was sent.</summary>
    UdpRejected,

    /// <summary>A protocol the endpoint does not speak yet (TCP arrives with ADR-0219's later tasks); nothing was sent.</summary>
    ProtocolNotSupported,
}
