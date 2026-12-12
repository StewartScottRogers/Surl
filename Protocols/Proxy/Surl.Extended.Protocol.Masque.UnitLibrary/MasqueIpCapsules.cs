using System.Net;
using System.Net.Sockets;
using Surl.Http3;
using Surl.Quic;

namespace Surl.Extended.Protocol.Masque;

/// <summary>The CONNECT-IP capsules of RFC 9484 section 4.7: <c>ADDRESS_ASSIGN</c>, <c>ADDRESS_REQUEST</c> and <c>ROUTE_ADVERTISEMENT</c>.</summary>
internal static class MasqueIpCapsules
{
    /// <summary>The capsule type of <c>ADDRESS_ASSIGN</c> (RFC 9484 section 4.7.1).</summary>
    public const ulong AddressAssignType = 0x01;

    /// <summary>The capsule type of <c>ADDRESS_REQUEST</c> (RFC 9484 section 4.7.2).</summary>
    public const ulong AddressRequestType = 0x02;

    /// <summary>The capsule type of <c>ROUTE_ADVERTISEMENT</c> (RFC 9484 section 4.7.3).</summary>
    public const ulong RouteAdvertisementType = 0x03;

    private const byte Ipv4Version = 4;
    private const byte Ipv6Version = 6;
    private const int Ipv4AddressLength = 4;
    private const int Ipv6AddressLength = 16;
    private const byte Ipv4Bits = 32;
    private const byte Ipv6Bits = 128;

    /// <summary>One address of an <c>ADDRESS_REQUEST</c>.</summary>
    /// <param name="RequestId">The request ID (never zero).</param>
    /// <param name="Version">The IP version, 4 or 6.</param>
    /// <param name="Address">The requested address, all zero for no preference.</param>
    /// <param name="PrefixLength">The requested prefix length.</param>
    public sealed record AddressRequest(ulong RequestId, byte Version, byte[] Address, byte PrefixLength);

    /// <summary>One entry of an <c>ADDRESS_ASSIGN</c>, always with the full prefix length (32 or 128).</summary>
    /// <param name="RequestId">The request ID it answers; 0 when it answers none.</param>
    /// <param name="Address">The address; all-zero (<c>0.0.0.0</c> or <c>::</c>) rejects the request (RFC 9484 section 4.7.2).</param>
    public sealed record Assignment(ulong RequestId, IPAddress Address);

    /// <summary>Writes an <c>ADDRESS_ASSIGN</c>.</summary>
    /// <param name="assignments">The entries.</param>
    /// <returns>The capsule.</returns>
    public static Http3Capsule AddressAssign(IEnumerable<Assignment> assignments)
    {
        List<byte> value = [];
        foreach (var assignment in assignments)
        {
            value.AddRange(QuicVariableLengthInteger.Encode(assignment.RequestId));
            var isIpv6 = assignment.Address.AddressFamily == AddressFamily.InterNetworkV6;
            value.Add(isIpv6 ? Ipv6Version : Ipv4Version);
            value.AddRange(assignment.Address.GetAddressBytes());
            value.Add(isIpv6 ? Ipv6Bits : Ipv4Bits);
        }

        return new Http3Capsule(AddressAssignType, [.. value]);
    }

    /// <summary>Writes a <c>ROUTE_ADVERTISEMENT</c> of the IPv4 ranges and then the IPv6 ranges (RFC 9484 section 4.7.3 sorts by IP version), all for one IP protocol.</summary>
    /// <param name="scope">The scope whose ranges and protocol are listed.</param>
    /// <returns>The capsule.</returns>
    public static Http3Capsule RouteAdvertisement(MasqueIpScope scope)
    {
        List<byte> value = [];
        foreach (var (start, end) in scope.Ranges)
        {
            value.Add(Ipv4Version);
            value.AddRange(MasqueIpAddressNumber.Bytes(start));
            value.AddRange(MasqueIpAddressNumber.Bytes(end));
            value.Add(scope.IpProtocol);
        }

        foreach (var (start, end) in scope.Ranges6)
        {
            value.Add(Ipv6Version);
            value.AddRange(MasqueIpAddressNumber.Bytes6(start));
            value.AddRange(MasqueIpAddressNumber.Bytes6(end));
            value.Add(scope.IpProtocol);
        }

        return new Http3Capsule(RouteAdvertisementType, [.. value]);
    }

    /// <summary>Reads the Requested Addresses of an <c>ADDRESS_REQUEST</c>.</summary>
    /// <param name="value">The capsule's value.</param>
    /// <returns>The requests, or <see langword="null"/> when the capsule is malformed or holds none (RFC 9484 section 4.7.2).</returns>
    public static List<AddressRequest>? TryReadAddressRequests(byte[] value)
    {
        List<AddressRequest> requests = [];
        var offset = 0;
        while (offset < value.Length)
        {
            var request = ReadRequest(value, ref offset);
            if (request is null)
            {
                return null;
            }

            requests.Add(request);
        }

        return requests.Count == 0 ? null : requests;
    }

    private static AddressRequest? ReadRequest(byte[] value, ref int offset)
    {
        if (!QuicVariableLengthInteger.TryRead(value.AsSpan(offset), out var id, out var idLength) || id == 0 || offset + idLength >= value.Length)
        {
            return null;
        }

        var version = value[offset + idLength];
        if (version is not (Ipv4Version or Ipv6Version))
        {
            return null;
        }

        var addressLength = version == Ipv4Version ? Ipv4AddressLength : Ipv6AddressLength;
        var addressStart = offset + idLength + 1;
        var end = addressStart + addressLength + 1;
        if (end > value.Length || value[end - 1] > (version == Ipv4Version ? Ipv4Bits : Ipv6Bits))
        {
            return null;
        }

        offset = end;
        return new AddressRequest(id, version, value[addressStart..(end - 1)], value[end - 1]);
    }
}
