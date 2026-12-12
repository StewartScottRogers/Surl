using System.Net;

namespace Surl.Extended.Protocol.Masque;

/// <summary>
/// The addresses and routes of a CONNECT-IP tunnel (ADR-0216 decision 5): the proxy's own address, the one address
/// <c>ADDRESS_ASSIGN</c> gives the client, and the IPv4 ranges the allowed-target rule admits, which
/// <c>ROUTE_ADVERTISEMENT</c> lists. BL-2797 adds the options that set them; until then they are these defaults.
/// </summary>
/// <param name="ProxyAddress">The proxy's address in the tunnel, which answers ICMP echo; IPv4.</param>
/// <param name="ClientAddress">The address assigned to the client, with prefix length 32; IPv4.</param>
/// <param name="AllowedRanges">The IPv4 ranges the allowed-target rule admits, as network and prefix length; IPv6 ranges are not advertised yet (BL-2799).</param>
public sealed record MasqueIpSettings(IPAddress ProxyAddress, IPAddress ClientAddress, IReadOnlyList<(IPAddress Network, int PrefixLength)> AllowedRanges)
{
    /// <summary>The defaults: <c>10.78.0.1</c>, <c>10.78.0.2</c> and loopback (<c>127.0.0.0/8</c>) only.</summary>
    public static MasqueIpSettings Default => new(IPAddress.Parse("10.78.0.1"), IPAddress.Parse("10.78.0.2"), [(IPAddress.Parse("127.0.0.0"), 8)]);
}
