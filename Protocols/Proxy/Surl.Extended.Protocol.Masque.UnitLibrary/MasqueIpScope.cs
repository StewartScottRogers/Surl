using System.Globalization;
using System.Net;
using System.Net.Sockets;
using Surl.Protocol.Abstractions;
using Surl.TunnelIp;

namespace Surl.Extended.Protocol.Masque;

/// <summary>
/// The destinations and IP protocol a CONNECT-IP request is scoped to (RFC 9484 sections 3 and 4.6): the ranges the
/// allowed-target rule admits, narrowed to the request's <c>target</c>, and its <c>ipproto</c>. They are what
/// <c>ROUTE_ADVERTISEMENT</c> lists and what packets must fall in; ICMP and ICMPv6 are always in scope (RFC 9484 section 4.7.3).
/// IPv6 ranges are held only when <see cref="MasqueIpSettings.IsIpv6Enabled"/>.
/// </summary>
internal sealed class MasqueIpScope
{
    private const int Ipv4Bits = 32;
    private const int Ipv6Bits = 128;

    private MasqueIpScope(IReadOnlyList<(uint Start, uint End)> ranges, IReadOnlyList<(UInt128 Start, UInt128 End)> ranges6, byte ipProtocol)
    {
        Ranges = ranges;
        Ranges6 = ranges6;
        IpProtocol = ipProtocol;
    }

    /// <summary>The sorted, non-overlapping inclusive IPv4 ranges.</summary>
    public IReadOnlyList<(uint Start, uint End)> Ranges { get; }

    /// <summary>The sorted, non-overlapping inclusive IPv6 ranges; none unless the tunnel carries IPv6.</summary>
    public IReadOnlyList<(UInt128 Start, UInt128 End)> Ranges6 { get; }

    /// <summary>The IP protocol packets are scoped to; 0 for all.</summary>
    public byte IpProtocol { get; }

    /// <summary>Scopes the tunnel.</summary>
    /// <param name="target">The request's <c>target</c>: <c>*</c>, an IP literal or prefix, or a DNS name.</param>
    /// <param name="ipProtocol">The request's <c>ipproto</c>, or <see cref="MasquePathClass.AnyIpProtocol"/>.</param>
    /// <param name="settings">The ranges the allowed-target rule admits.</param>
    /// <param name="failure">Why the tunnel cannot be opened, when the result is <see langword="null"/>.</param>
    /// <returns>The scope, or <see langword="null"/> for a target the rule refuses, an IPv6 target when the tunnel carries no IPv6, or a name (no resolver here).</returns>
    public static MasqueIpScope? TryCreate(string target, int ipProtocol, MasqueIpSettings settings, out OriginConnectionFailure failure)
    {
        failure = default;
        var protocol = (byte)Math.Max(ipProtocol, 0);
        if (target == "*")
        {
            return new MasqueIpScope(AllowedRanges(settings), AllowedRanges6(settings), protocol);
        }

        // The template has vetted the target: an IP literal or prefix ("address" or "address/length", RFC 9484 section 4.6), or a name.
        var parts = target.Split('/');
        if (!IPAddress.TryParse(parts[0], out var literal))
        {
            failure = OriginConnectionFailure.HostNotFound;
            return null;
        }

        var isIpv6 = literal.AddressFamily == AddressFamily.InterNetworkV6;
        if (isIpv6 && !settings.IsIpv6Enabled)
        {
            failure = OriginConnectionFailure.Unreachable;
            return null;
        }

        var length = parts.Length > 1 ? int.Parse(parts[1], CultureInfo.InvariantCulture) : isIpv6 ? Ipv6Bits : Ipv4Bits;
        var scope = isIpv6
            ? new MasqueIpScope([], Narrow(AllowedRanges6(settings), ToRange6((literal, length))), protocol)
            : new MasqueIpScope(Narrow(AllowedRanges(settings), ToRange((literal, length))), [], protocol);
        if (scope.Ranges.Count + scope.Ranges6.Count == 0)
        {
            failure = OriginConnectionFailure.NotAllowed;
            return null;
        }

        return scope;
    }

    /// <summary>Says whether a packet to <paramref name="destination"/> of <paramref name="protocol"/> is in scope.</summary>
    /// <param name="destination">The destination address, IPv4 or IPv6.</param>
    /// <param name="protocol">The packet's IP protocol or IPv6 next header.</param>
    /// <returns><see langword="true"/> when in scope.</returns>
    public bool Covers(IPAddress destination, byte protocol)
    {
        var isIpv6 = destination.AddressFamily == AddressFamily.InterNetworkV6;
        var number = isIpv6 ? MasqueIpAddressNumber.Of6(destination) : MasqueIpAddressNumber.Of(destination);
        var isInRange = isIpv6
            ? Ranges6.Any(range => number >= range.Start && number <= range.End)
            : Ranges.Any(range => number >= range.Start && number <= range.End);
        return isInRange && (IpProtocol == 0 || protocol == IpProtocol || protocol == (isIpv6 ? Ipv6NextHeaders.Icmpv6 : Ipv4Protocols.Icmp));
    }

    private static List<(uint Start, uint End)> AllowedRanges(MasqueIpSettings settings) =>
        Merge([.. settings.AllowedRanges.Where(range => range.Network.AddressFamily == AddressFamily.InterNetwork).Select(ToRange)]);

    private static List<(UInt128 Start, UInt128 End)> AllowedRanges6(MasqueIpSettings settings) =>
        settings.IsIpv6Enabled
            ? Merge([.. settings.AllowedRanges.Where(range => range.Network.AddressFamily == AddressFamily.InterNetworkV6).Select(ToRange6)])
            : [];

    private static (uint Start, uint End) ToRange((IPAddress Network, int PrefixLength) range)
    {
        var mask = range.PrefixLength == 0 ? 0u : uint.MaxValue << (Ipv4Bits - range.PrefixLength);
        var start = MasqueIpAddressNumber.Of(range.Network) & mask;
        return (start, start | ~mask);
    }

    private static (UInt128 Start, UInt128 End) ToRange6((IPAddress Network, int PrefixLength) range)
    {
        var mask = range.PrefixLength == 0 ? UInt128.Zero : UInt128.MaxValue << (Ipv6Bits - range.PrefixLength);
        var start = MasqueIpAddressNumber.Of6(range.Network) & mask;
        return (start, start | ~mask);
    }

    private static List<(T Start, T End)> Narrow<T>(List<(T Start, T End)> allowed, (T Start, T End) target)
        where T : struct, System.Numerics.IBinaryInteger<T> =>
        [.. allowed
            .Select(range => (Start: T.Max(range.Start, target.Start), End: T.Min(range.End, target.End)))
            .Where(range => range.Start <= range.End)];

    // Sorts the ranges and joins those that overlap or touch; a range starting just above the end before it touches it (no overflow: it starts above 0).
    private static List<(T Start, T End)> Merge<T>(List<(T Start, T End)> ranges)
        where T : struct, System.Numerics.IBinaryInteger<T>
    {
        ranges.Sort();
        List<(T Start, T End)> merged = [];
        foreach (var range in ranges)
        {
            if (merged.Count > 0 && (range.Start <= merged[^1].End || range.Start - T.One == merged[^1].End))
            {
                merged[^1] = (merged[^1].Start, T.Max(merged[^1].End, range.End));
            }
            else
            {
                merged.Add(range);
            }
        }

        return merged;
    }
}
