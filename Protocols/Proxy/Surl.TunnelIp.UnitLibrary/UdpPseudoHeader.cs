using System.Net;
using System.Net.Sockets;

namespace Surl.TunnelIp;

/// <summary>The IPv4 pseudo-header that UDP's checksum covers (RFC 768).</summary>
internal static class UdpPseudoHeader
{
    /// <summary>Adds the pseudo-header, then the datagram bytes, to a sum; false when an address is not IPv4.</summary>
    internal static bool TryChecksum(IPAddress source, IPAddress destination, ReadOnlySpan<byte> datagram, out ushort checksum)
    {
        Span<byte> pseudoHeader = stackalloc byte[12];
        checksum = 0;
        if (source.AddressFamily != AddressFamily.InterNetwork || destination.AddressFamily != AddressFamily.InterNetwork)
        {
            return false;
        }

        source.TryWriteBytes(pseudoHeader[..4], out _);
        destination.TryWriteBytes(pseudoHeader.Slice(4, 4), out _);
        pseudoHeader[9] = Ipv4Protocols.Udp;
        pseudoHeader[10] = (byte)(datagram.Length >> 8);
        pseudoHeader[11] = (byte)datagram.Length;
        checksum = InternetChecksum.Finish(InternetChecksum.Add(datagram, InternetChecksum.Add(pseudoHeader, 0)));
        return true;
    }
}
