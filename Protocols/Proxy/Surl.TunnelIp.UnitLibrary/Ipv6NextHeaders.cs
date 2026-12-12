namespace Surl.TunnelIp;

/// <summary>The IPv6 Next Header values this library knows (RFC 8200 section 4; the IANA protocol numbers).</summary>
public static class Ipv6NextHeaders
{
    /// <summary>Hop-by-Hop Options header (RFC 8200 section 4.3).</summary>
    public const byte HopByHopOptions = 0;

    /// <summary>TCP (RFC 9293).</summary>
    public const byte Tcp = 6;

    /// <summary>UDP (RFC 768).</summary>
    public const byte Udp = 17;

    /// <summary>Routing header (RFC 8200 section 4.4).</summary>
    public const byte Routing = 43;

    /// <summary>Fragment header (RFC 8200 section 4.5).</summary>
    public const byte Fragment = 44;

    /// <summary>Authentication header (RFC 4302).</summary>
    public const byte Authentication = 51;

    /// <summary>ICMPv6 (RFC 4443).</summary>
    public const byte Icmpv6 = 58;

    /// <summary>Destination Options header (RFC 8200 section 4.6).</summary>
    public const byte DestinationOptions = 60;
}
