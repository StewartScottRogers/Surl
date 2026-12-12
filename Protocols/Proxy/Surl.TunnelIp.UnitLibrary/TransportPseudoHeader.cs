using System.Net;
using System.Net.Sockets;

namespace Surl.TunnelIp;

/// <summary>The IPv4 pseudo-header that the UDP (RFC 768) and TCP (RFC 9293 section 3.1) checksums cover.</summary>
internal static class TransportPseudoHeader
{
    /// <summary>Sums the pseudo-header, then the transport bytes, into a checksum; false when an address is not IPv4.</summary>
    internal static bool TryChecksum(byte protocol, IPAddress source, IPAddress destination, ReadOnlySpan<byte> datagram, out ushort checksum)
    {
        Span<byte> pseudoHeader = stackalloc byte[12];
        checksum = 0;
        if (source.AddressFamily != AddressFamily.InterNetwork || destination.AddressFamily != AddressFamily.InterNetwork)
        {
            return false;
        }

        source.TryWriteBytes(pseudoHeader[..4], out _);
        destination.TryWriteBytes(pseudoHeader.Slice(4, 4), out _);
        pseudoHeader[9] = protocol;
        pseudoHeader[10] = (byte)(datagram.Length >> 8);
        pseudoHeader[11] = (byte)datagram.Length;
        checksum = InternetChecksum.Finish(InternetChecksum.Add(datagram, InternetChecksum.Add(pseudoHeader, 0)));
        return true;
    }
}
