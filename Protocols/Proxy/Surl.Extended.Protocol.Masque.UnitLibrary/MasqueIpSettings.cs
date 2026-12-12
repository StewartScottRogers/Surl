using System.Net;

namespace Surl.Extended.Protocol.Masque;

/// <summary>
/// The addresses and routes of a CONNECT-IP tunnel (ADR-0216 decision 5): the proxy's own address, the one address
/// <c>ADDRESS_ASSIGN</c> gives the client, and the IPv4 ranges the allowed-target rule admits, which
/// <c>ROUTE_ADVERTISEMENT</c> lists. BL-2797 adds the options that set them; until then they are these defaults.
/// </summary>
/// <param name="ProxyAddress">The proxy's address in the tunnel, which answers ICMP echo; IPv4.</param>
/// <param name="ClientAddress">The address assigned to the client, with prefix length 32; IPv4.</param>
/// <param name="AllowedRanges">The ranges the allowed-target rule admits, as network and prefix length, IPv4 and IPv6; the IPv6 ones count only when <see cref="IsIpv6Enabled"/>.</param>
/// <param name="ProxyAddressV6">The proxy's IPv6 address in the tunnel, which answers ICMPv6 echo; <see langword="null"/> carries no IPv6.</param>
/// <param name="ClientAddressV6">The IPv6 address assigned to the client, with prefix length 128; <see langword="null"/> carries no IPv6.</param>
public sealed record MasqueIpSettings(
    IPAddress ProxyAddress,
    IPAddress ClientAddress,
    IReadOnlyList<(IPAddress Network, int PrefixLength)> AllowedRanges,
    IPAddress? ProxyAddressV6 = null,
    IPAddress? ClientAddressV6 = null)
{
    /// <summary>Whether the tunnel carries IPv6 (BL-2799): it has both IPv6 addresses. Without them an IPv6 packet is dropped and an IPv6 target refused.</summary>
    public bool IsIpv6Enabled => ProxyAddressV6 is not null && ClientAddressV6 is not null;

    /// <summary>The defaults with IPv6 as well: <c>fd78::1</c> for the proxy, <c>fd78::2</c> for the client and the IPv6 loopback (<c>::1/128</c>) also allowed.</summary>
    public static MasqueIpSettings DefaultWithIpv6 => new(
        IPAddress.Parse("10.78.0.1"),
        IPAddress.Parse("10.78.0.2"),
        [(IPAddress.Parse("127.0.0.0"), 8), (IPAddress.IPv6Loopback, 128)],
        IPAddress.Parse("fd78::1"),
        IPAddress.Parse("fd78::2"));

    /// <summary>The defaults: <c>10.78.0.1</c>, <c>10.78.0.2</c> and loopback (<c>127.0.0.0/8</c>) only.</summary>
    public static MasqueIpSettings Default => new(IPAddress.Parse("10.78.0.1"), IPAddress.Parse("10.78.0.2"), [(IPAddress.Parse("127.0.0.0"), 8)]);
}
