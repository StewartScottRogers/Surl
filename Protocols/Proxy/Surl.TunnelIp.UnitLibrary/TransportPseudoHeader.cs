using System.Net;
using System.Net.Sockets;

namespace Surl.TunnelIp;

/// <summary>
/// The pseudo-header that the UDP (RFC 768, RFC 8200 section 8.1), TCP (RFC 9293 section 3.1) and ICMPv6 (RFC 4443 section 2.3) checksums cover:
/// 12 bytes over IPv4 addresses, 40 over IPv6 addresses (source, destination, upper-layer length as 32 bits, three zero bytes, the next header).
/// </summary>
internal static class TransportPseudoHeader
{
    private const int Ipv4Length = 12;
    private const int Ipv6Length = 40;

    /// <summary>Sums the pseudo-header, then the transport bytes, into a checksum; false when the addresses are not both IPv4 or both IPv6.</summary>
    internal static bool TryChecksum(byte protocol, IPAddress source, IPAddress destination, ReadOnlySpan<byte> datagram, out ushort checksum)
    {
        checksum = 0;
        if (source.AddressFamily == AddressFamily.InterNetwork && destination.AddressFamily == AddressFamily.InterNetwork)
        {
            Span<byte> ipv4 = stackalloc byte[Ipv4Length];
            source.TryWriteBytes(ipv4[..4], out _);
            destination.TryWriteBytes(ipv4.Slice(4, 4), out _);
            ipv4[9] = protocol;
            ipv4[10] = (byte)(datagram.Length >> 8);
            ipv4[11] = (byte)datagram.Length;
            checksum = Sum(ipv4, datagram);
            return true;
        }

        if (source.AddressFamily == AddressFamily.InterNetworkV6 && destination.AddressFamily == AddressFamily.InterNetworkV6)
        {
            Span<byte> ipv6 = stackalloc byte[Ipv6Length];
            source.TryWriteBytes(ipv6[..16], out _);
            destination.TryWriteBytes(ipv6.Slice(16, 16), out _);
            ipv6[34] = (byte)(datagram.Length >> 8);
            ipv6[35] = (byte)datagram.Length;
            ipv6[39] = protocol;
            checksum = Sum(ipv6, datagram);
            return true;
        }

        return false;
    }

    /// <summary>The checksum of <paramref name="datagram"/> under the pseudo-header the addresses give.</summary>
    /// <exception cref="ArgumentException">The addresses are not both IPv4 or both IPv6 (a caller's bug; packets the endpoint reads have been checked).</exception>
    internal static ushort Checksum(byte protocol, IPAddress source, IPAddress destination, ReadOnlySpan<byte> datagram) =>
        TryChecksum(protocol, source, destination, datagram, out var checksum)
            ? checksum
            : throw new ArgumentException("A checksum over a pseudo-header needs two addresses of one family, IPv4 or IPv6.", nameof(source));

    private static ushort Sum(ReadOnlySpan<byte> pseudoHeader, ReadOnlySpan<byte> datagram) =>
        InternetChecksum.Finish(InternetChecksum.Add(datagram, InternetChecksum.Add(pseudoHeader, 0)));
}
