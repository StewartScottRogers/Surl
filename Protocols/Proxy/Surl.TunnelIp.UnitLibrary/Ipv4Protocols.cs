namespace Surl.TunnelIp;

/// <summary>The IPv4 protocol numbers this library knows (RFC 791; the IANA protocol numbers).</summary>
public static class Ipv4Protocols
{
    /// <summary>ICMP (RFC 792).</summary>
    public const byte Icmp = 1;

    /// <summary>TCP (RFC 9293).</summary>
    public const byte Tcp = 6;

    /// <summary>UDP (RFC 768).</summary>
    public const byte Udp = 17;
}
