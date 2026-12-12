using System.Buffers.Binary;
using System.Net;

namespace Surl.TunnelIp;

/// <summary>Reads the bytes of a TCP segment (RFC 9293 section 3.1). Hostile bytes give a named outcome, never an exception.</summary>
public static class TcpSegmentReader
{
    /// <summary>The length of a header without options.</summary>
    public const int HeaderLength = 20;

    private const byte KnownFlagsMask = 0x3F;

    /// <summary>Reads one segment.</summary>
    /// <param name="bytes">The IPv4 or IPv6 payload.</param>
    /// <param name="source">The packet's source address, for the pseudo-header.</param>
    /// <param name="destination">The packet's destination address, for the pseudo-header.</param>
    /// <returns>The outcome, and the segment when it is accepted.</returns>
    public static TcpReadResult Read(ReadOnlySpan<byte> bytes, IPAddress source, IPAddress destination)
    {
        if (bytes.Length < HeaderLength)
        {
            return new TcpReadResult(TcpReadOutcome.Truncated, null);
        }

        var headerLength = (bytes[12] >> 4) * 4;
        if (headerLength < HeaderLength || headerLength > bytes.Length)
        {
            return new TcpReadResult(TcpReadOutcome.InvalidDataOffset, null);
        }

        if (!TransportPseudoHeader.TryChecksum(Ipv4Protocols.Tcp, source, destination, bytes, out var checksum))
        {
            return new TcpReadResult(TcpReadOutcome.AddressesNotOneFamily, null);
        }

        if (checksum != 0)
        {
            return new TcpReadResult(TcpReadOutcome.BadChecksum, null);
        }

        if (!TcpOptions.TryReadMaxSegmentSize(bytes[HeaderLength..headerLength], out var maxSegmentSize))
        {
            return new TcpReadResult(TcpReadOutcome.MalformedOption, null);
        }

        var segment = new TcpSegment(
            BinaryPrimitives.ReadUInt16BigEndian(bytes),
            BinaryPrimitives.ReadUInt16BigEndian(bytes[2..]),
            BinaryPrimitives.ReadUInt32BigEndian(bytes[4..]),
            BinaryPrimitives.ReadUInt32BigEndian(bytes[8..]),
            (TcpFlags)(bytes[13] & KnownFlagsMask),
            BinaryPrimitives.ReadUInt16BigEndian(bytes[14..]),
            maxSegmentSize,
            bytes[headerLength..].ToArray());
        return new TcpReadResult(TcpReadOutcome.Accepted, segment);
    }
}
