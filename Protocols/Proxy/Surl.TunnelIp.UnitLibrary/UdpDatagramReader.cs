using System.Buffers.Binary;
using System.Net;

namespace Surl.TunnelIp;

/// <summary>Reads the bytes of a UDP datagram (RFC 768). Hostile bytes give a named outcome, never an exception.</summary>
public static class UdpDatagramReader
{
    /// <summary>The length of a UDP header.</summary>
    public const int HeaderLength = 8;

    /// <summary>Reads one datagram.</summary>
    /// <param name="bytes">The IPv4 payload.</param>
    /// <param name="source">The packet's source address, for the pseudo-header.</param>
    /// <param name="destination">The packet's destination address, for the pseudo-header.</param>
    /// <returns>The outcome, and the datagram when it is accepted.</returns>
    public static UdpReadResult Read(ReadOnlySpan<byte> bytes, IPAddress source, IPAddress destination)
    {
        if (bytes.Length < HeaderLength)
        {
            return new UdpReadResult(UdpReadOutcome.Truncated, null);
        }

        var length = BinaryPrimitives.ReadUInt16BigEndian(bytes[4..]);
        if (length != bytes.Length)
        {
            return new UdpReadResult(UdpReadOutcome.LengthMismatch, null);
        }

        // A checksum field of 0 means the sender computed none (RFC 768).
        var hasChecksum = BinaryPrimitives.ReadUInt16BigEndian(bytes[6..]) != 0;
        if (!TransportPseudoHeader.TryChecksum(Ipv4Protocols.Udp, source, destination, bytes, out var checksum))
        {
            return new UdpReadResult(UdpReadOutcome.AddressNotIpv4, null);
        }

        if (hasChecksum && checksum != 0)
        {
            return new UdpReadResult(UdpReadOutcome.BadChecksum, null);
        }

        var datagram = new UdpDatagram(
            BinaryPrimitives.ReadUInt16BigEndian(bytes),
            BinaryPrimitives.ReadUInt16BigEndian(bytes[2..]),
            bytes[HeaderLength..].ToArray());
        return new UdpReadResult(UdpReadOutcome.Accepted, datagram);
    }
}
