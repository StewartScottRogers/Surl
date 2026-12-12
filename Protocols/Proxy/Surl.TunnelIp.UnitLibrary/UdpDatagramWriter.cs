using System.Buffers.Binary;
using System.Net;

namespace Surl.TunnelIp;

/// <summary>Writes the bytes of a UDP datagram (RFC 768) with its checksum over the IPv4 or IPv6 pseudo-header.</summary>
public static class UdpDatagramWriter
{
    /// <summary>The largest payload that fits a 16-bit length field after the header.</summary>
    public const int MaxPayloadLength = ushort.MaxValue - UdpDatagramReader.HeaderLength;

    /// <summary>Writes <paramref name="datagram"/>.</summary>
    /// <param name="datagram">The datagram; its payload at most <see cref="MaxPayloadLength"/>.</param>
    /// <param name="source">The packet's source address, for the pseudo-header; IPv4 or IPv6, the same family as <paramref name="destination"/>.</param>
    /// <param name="destination">The packet's destination address, for the pseudo-header; IPv4 or IPv6, the same family as <paramref name="source"/>.</param>
    /// <returns>The header followed by the payload; a computed checksum of 0 is sent as 0xFFFF (RFC 768).</returns>
    /// <exception cref="ArgumentException">The addresses are not of one family, or the payload is too long to write.</exception>
    public static byte[] Write(UdpDatagram datagram, IPAddress source, IPAddress destination)
    {
        ArgumentNullException.ThrowIfNull(datagram);
        if (datagram.Payload.Length > MaxPayloadLength)
        {
            throw new ArgumentException("The payload does not fit a 16-bit length.", nameof(datagram));
        }

        var bytes = new byte[UdpDatagramReader.HeaderLength + datagram.Payload.Length];
        BinaryPrimitives.WriteUInt16BigEndian(bytes, datagram.SourcePort);
        BinaryPrimitives.WriteUInt16BigEndian(bytes.AsSpan(2), datagram.DestinationPort);
        BinaryPrimitives.WriteUInt16BigEndian(bytes.AsSpan(4), (ushort)bytes.Length);
        datagram.Payload.Span.CopyTo(bytes.AsSpan(UdpDatagramReader.HeaderLength));
        if (!TransportPseudoHeader.TryChecksum(Ipv4Protocols.Udp, source, destination, bytes, out var checksum))
        {
            throw new ArgumentException("A UDP checksum needs two addresses of one family.", nameof(source));
        }

        BinaryPrimitives.WriteUInt16BigEndian(bytes.AsSpan(6), checksum == 0 ? (ushort)0xFFFF : checksum);
        return bytes;
    }
}
