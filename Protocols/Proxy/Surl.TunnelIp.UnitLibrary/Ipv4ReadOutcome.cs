namespace Surl.TunnelIp;

/// <summary>What reading the bytes of an IPv4 packet found.</summary>
public enum Ipv4ReadOutcome
{
    /// <summary>A well-formed packet within ADR-0219's scope.</summary>
    Accepted,

    /// <summary>Fewer than the 20 bytes of a header.</summary>
    Truncated,

    /// <summary>The version field is not 4.</summary>
    NotIpv4,

    /// <summary>The header length field is below the 5 words a header needs.</summary>
    InvalidHeaderLength,

    /// <summary>The header carries options, which the endpoint does not accept.</summary>
    OptionsNotSupported,

    /// <summary>The header checksum is wrong (RFC 1071).</summary>
    BadHeaderChecksum,

    /// <summary>The total length is below the header or beyond the bytes given.</summary>
    TotalLengthMismatch,

    /// <summary>The packet is a fragment (More Fragments set or a fragment offset), which the endpoint does not reassemble.</summary>
    Fragment,
}
