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

    /// <summary>The two addresses given are not both IPv4 or both IPv6, so the pseudo-header cannot be formed.</summary>
    AddressesNotOneFamily,
}
