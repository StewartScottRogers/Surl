using System.Buffers.Binary;
using System.Net.Sockets;

namespace Surl.TunnelIp;

/// <summary>Writes the bytes of an IPv6 packet (RFC 8200 section 3): no extension headers, traffic class and flow label 0.</summary>
public static class Ipv6PacketWriter
{
    /// <summary>The largest payload a 16-bit payload length holds.</summary>
    public const int MaxPayloadLength = ushort.MaxValue;

    /// <summary>Writes <paramref name="packet"/>.</summary>
    /// <param name="packet">The packet; both addresses must be IPv6 and the payload at most <see cref="MaxPayloadLength"/>.</param>
    /// <returns>The header followed by the payload.</returns>
    /// <exception cref="ArgumentException">The packet has an address that is not IPv6, or a payload too long to write.</exception>
    public static byte[] Write(Ipv6Packet packet)
    {
        ArgumentNullException.ThrowIfNull(packet);
        if (packet.Source.AddressFamily != AddressFamily.InterNetworkV6 || packet.Destination.AddressFamily != AddressFamily.InterNetworkV6)
        {
            throw new ArgumentException("An IPv6 packet needs IPv6 addresses.", nameof(packet));
        }

        if (packet.Payload.Length > MaxPayloadLength)
        {
            throw new ArgumentException("The payload does not fit a 16-bit payload length.", nameof(packet));
        }

        var bytes = new byte[Ipv6PacketReader.HeaderLength + packet.Payload.Length];
        bytes[0] = 0x60;
        BinaryPrimitives.WriteUInt16BigEndian(bytes.AsSpan(4), (ushort)packet.Payload.Length);
        bytes[6] = packet.NextHeader;
        bytes[7] = packet.HopLimit;
        packet.Source.TryWriteBytes(bytes.AsSpan(8, 16), out _);
        packet.Destination.TryWriteBytes(bytes.AsSpan(24, 16), out _);
        packet.Payload.Span.CopyTo(bytes.AsSpan(Ipv6PacketReader.HeaderLength));
        return bytes;
    }
}
