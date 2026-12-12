namespace Surl.TunnelIp;

/// <summary>What <see cref="TcpSegmentReader.Read"/> found.</summary>
public enum TcpReadOutcome
{
    /// <summary>A well-formed segment with a correct checksum.</summary>
    Accepted,

    /// <summary>Fewer bytes than the 20-byte fixed header.</summary>
    Truncated,

    /// <summary>The data offset is under 5 words or past the end of the bytes.</summary>
    InvalidDataOffset,

    /// <summary>The two addresses are not both IPv4 or both IPv6, so the pseudo-header cannot be built.</summary>
    AddressesNotOneFamily,

    /// <summary>The checksum over the pseudo-header, header and data is wrong.</summary>
    BadChecksum,

    /// <summary>An option has a length that runs past the options, is under 2, or is not 4 for the MSS option.</summary>
    MalformedOption,
}
