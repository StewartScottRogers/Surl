using System.Diagnostics.CodeAnalysis;
using System.Net.Sockets;

namespace Surl.Conformance.UpstreamTestCases;

/// <summary>
/// Resolves a host name through the system's resolver, as upstream's <c>resolve --ipv6</c> does.
/// </summary>
[ExcludeFromCodeCoverage(Justification = "Asks the system's resolver; covered by DnsUpstreamTestCaseHostResolverTests (Integration).")]
public sealed class DnsUpstreamTestCaseHostResolver : IUpstreamTestCaseHostResolver
{
    /// <inheritdoc/>
    public bool ResolvesToIPv6Address(string host)
    {
        if (!Socket.OSSupportsIPv6)
        {
            return false;
        }

        try
        {
            return System.Net.Dns.GetHostAddresses(host, AddressFamily.InterNetworkV6).Length > 0;
        }
        catch (SocketException)
        {
            return false;
        }
    }
}
