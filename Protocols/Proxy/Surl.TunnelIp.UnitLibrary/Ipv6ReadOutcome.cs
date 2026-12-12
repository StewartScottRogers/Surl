namespace Surl.TunnelIp;

/// <summary>What reading the bytes of an IPv6 packet found.</summary>
public enum Ipv6ReadOutcome
{
    /// <summary>A well-formed packet within ADR-0219's scope.</summary>
    Accepted,

    /// <summary>Fewer than the 40 bytes of a header.</summary>
    Truncated,

    /// <summary>The version field is not 6.</summary>
    NotIpv6,

    /// <summary>The payload length says more bytes than were given.</summary>
    PayloadLengthMismatch,

    /// <summary>The Next Header is the Fragment header (44), which the endpoint does not reassemble.</summary>
    FragmentHeader,

    /// <summary>The Next Header is a hop-by-hop, routing, destination options or authentication header, which the endpoint does not parse.</summary>
    ExtensionHeaderNotSupported,
}
