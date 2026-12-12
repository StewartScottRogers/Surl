using System.Globalization;
using System.Net;
using System.Net.Sockets;
using Surl.Protocol.Abstractions;
using Surl.TunnelIp;

namespace Surl.Extended.Protocol.Masque;

/// <summary>
/// The IPv4 destinations and IP protocol a CONNECT-IP request is scoped to (RFC 9484 sections 3 and 4.6): the ranges the
/// allowed-target rule admits, narrowed to the request's <c>target</c>, and its <c>ipproto</c>. They are what
/// <c>ROUTE_ADVERTISEMENT</c> lists and what packets must fall in; ICMP is always in scope (RFC 9484 section 4.7.3).
/// </summary>
internal sealed class MasqueIpScope
{
    private const int Ipv4Bits = 32;

    private MasqueIpScope(IReadOnlyList<(uint Start, uint End)> ranges, byte ipProtocol)
    {
        Ranges = ranges;
        IpProtocol = ipProtocol;
    }

    /// <summary>The sorted, non-overlapping inclusive ranges.</summary>
    public IReadOnlyList<(uint Start, uint End)> Ranges { get; }

    /// <summary>The IP protocol packets are scoped to; 0 for all.</summary>
    public byte IpProtocol { get; }

    /// <summary>Scopes the tunnel.</summary>
    /// <param name="target">The request's <c>target</c>: <c>*</c>, an IP literal or a DNS name.</param>
    /// <param name="ipProtocol">The request's <c>ipproto</c>, or <see cref="MasquePathClass.AnyIpProtocol"/>.</param>
    /// <param name="settings">The ranges the allowed-target rule admits.</param>
    /// <param name="failure">Why the tunnel cannot be opened, when the result is <see langword="null"/>.</param>
    /// <returns>The scope, or <see langword="null"/> for an IPv4 target the rule refuses, an IPv6 target (BL-2799) or a name (no resolver here).</returns>
    public static MasqueIpScope? TryCreate(string target, int ipProtocol, MasqueIpSettings settings, out OriginConnectionFailure failure)
    {
        failure = default;
        var allowed = Merge([.. settings.AllowedRanges.Where(range => range.Network.AddressFamily == AddressFamily.InterNetwork).Select(ToRange)]);
        var protocol = (byte)Math.Max(ipProtocol, 0);
        if (target == "*")
        {
            return new MasqueIpScope(allowed, protocol);
        }

        // The template has vetted the target: an IP literal or prefix ("address" or "address/length", RFC 9484 section 4.6), or a name.
        var parts = target.Split('/');
        if (!IPAddress.TryParse(parts[0], out var literal))
        {
            failure = OriginConnectionFailure.HostNotFound;
            return null;
        }

        if (literal.AddressFamily != AddressFamily.InterNetwork)
        {
            failure = OriginConnectionFailure.Unreachable;
            return null;
        }

        var length = parts.Length > 1 ? int.Parse(parts[1], CultureInfo.InvariantCulture) : Ipv4Bits;
        var (targetStart, targetEnd) = ToRange((literal, length));
        var narrowed = allowed
            .Select(range => (Start: Math.Max(range.Start, targetStart), End: Math.Min(range.End, targetEnd)))
            .Where(range => range.Start <= range.End)
            .ToList();
        if (narrowed.Count == 0)
        {
            failure = OriginConnectionFailure.NotAllowed;
            return null;
        }

        return new MasqueIpScope(narrowed, protocol);
    }

    /// <summary>Says whether a packet to <paramref name="destination"/> of <paramref name="protocol"/> is in scope.</summary>
    /// <param name="destination">The destination address.</param>
    /// <param name="protocol">The packet's IP protocol.</param>
    /// <returns><see langword="true"/> when in scope.</returns>
    public bool Covers(IPAddress destination, byte protocol)
    {
        var number = MasqueIpAddressNumber.Of(destination);
        return Ranges.Any(range => number >= range.Start && number <= range.End)
            && (IpProtocol == 0 || protocol == IpProtocol || protocol == Ipv4Protocols.Icmp);
    }

    private static (uint Start, uint End) ToRange((IPAddress Network, int PrefixLength) range)
    {
        var mask = range.PrefixLength == 0 ? 0u : uint.MaxValue << (Ipv4Bits - range.PrefixLength);
        var start = MasqueIpAddressNumber.Of(range.Network) & mask;
        return (start, start | ~mask);
    }

    private static List<(uint Start, uint End)> Merge(List<(uint Start, uint End)> ranges)
    {
        ranges.Sort();
        List<(uint Start, uint End)> merged = [];
        foreach (var range in ranges)
        {
            if (merged.Count > 0 && (ulong)range.Start <= (ulong)merged[^1].End + 1)
            {
                merged[^1] = (merged[^1].Start, Math.Max(merged[^1].End, range.End));
            }
            else
            {
                merged.Add(range);
            }
        }

        return merged;
    }
}
