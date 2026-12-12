namespace Surl.TunnelIp;

/// <summary>What reading the bytes of a UDP datagram found.</summary>
public enum UdpReadOutcome
{
    /// <summary>A well-formed datagram.</summary>
    Accepted,

    /// <summary>Fewer than the 8 bytes of a header.</summary>
    Truncated,

    /// <summary>The length field is below the header or differs from the bytes given.</summary>
    LengthMismatch,

    /// <summary>A non-zero checksum that does not match the pseudo-header and the datagram (RFC 768, RFC 1071).</summary>
    BadChecksum,

    /// <summary>An address given is not IPv4, so the IPv4 pseudo-header cannot be formed.</summary>
    AddressNotIpv4,
}
