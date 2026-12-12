using System.Buffers.Binary;
using System.Net;

namespace Surl.TunnelIp;

/// <summary>Writes the bytes of a TCP segment (RFC 9293 section 3.1) with its checksum over the IPv4 or IPv6 pseudo-header.</summary>
public static class TcpSegmentWriter
{
    /// <summary>The longest data a segment with the MSS option can carry inside one IP packet.</summary>
    public const int MaxPayloadLength = Ipv4PacketWriter.MaxPayloadLength - TcpSegmentReader.HeaderLength - 4;

    private const int MaxSegmentSizeOptionLength = 4;
    private const byte MaxSegmentSizeKind = 2;

    /// <summary>Writes <paramref name="segment"/>.</summary>
    /// <param name="segment">The segment; its payload at most <see cref="MaxPayloadLength"/>.</param>
    /// <param name="source">The packet's source address, for the pseudo-header; IPv4 or IPv6, the same family as <paramref name="destination"/>.</param>
    /// <param name="destination">The packet's destination address, for the pseudo-header; IPv4 or IPv6, the same family as <paramref name="source"/>.</param>
    /// <returns>The header, the MSS option when the segment has one, and the payload. The urgent pointer is 0.</returns>
    /// <exception cref="ArgumentException">The addresses are not of one family, or the payload is too long to write.</exception>
    public static byte[] Write(TcpSegment segment, IPAddress source, IPAddress destination)
    {
        ArgumentNullException.ThrowIfNull(segment);
        if (segment.Payload.Length > MaxPayloadLength)
        {
            throw new ArgumentException("The payload does not fit one IP packet.", nameof(segment));
        }

        var headerLength = TcpSegmentReader.HeaderLength + (segment.MaxSegmentSize is null ? 0 : MaxSegmentSizeOptionLength);
        var bytes = new byte[headerLength + segment.Payload.Length];
        BinaryPrimitives.WriteUInt16BigEndian(bytes, segment.SourcePort);
        BinaryPrimitives.WriteUInt16BigEndian(bytes.AsSpan(2), segment.DestinationPort);
        BinaryPrimitives.WriteUInt32BigEndian(bytes.AsSpan(4), segment.Sequence);
        BinaryPrimitives.WriteUInt32BigEndian(bytes.AsSpan(8), segment.Acknowledgement);
        bytes[12] = (byte)((headerLength / 4) << 4);
        bytes[13] = (byte)segment.Flags;
        BinaryPrimitives.WriteUInt16BigEndian(bytes.AsSpan(14), segment.Window);
        if (segment.MaxSegmentSize is { } maxSegmentSize)
        {
            bytes[20] = MaxSegmentSizeKind;
            bytes[21] = MaxSegmentSizeOptionLength;
            BinaryPrimitives.WriteUInt16BigEndian(bytes.AsSpan(22), maxSegmentSize);
        }

        segment.Payload.Span.CopyTo(bytes.AsSpan(headerLength));
        if (!TransportPseudoHeader.TryChecksum(Ipv4Protocols.Tcp, source, destination, bytes, out var checksum))
        {
            throw new ArgumentException("A TCP checksum needs two addresses of one family.", nameof(source));
        }

        BinaryPrimitives.WriteUInt16BigEndian(bytes.AsSpan(16), checksum);
        return bytes;
    }
}
