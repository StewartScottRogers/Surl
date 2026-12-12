using System.Buffers.Binary;
using System.Net;
using System.Net.Sockets;

namespace Surl.TunnelIp;

/// <summary>Writes the bytes of an IPv4 packet (RFC 791): no options, Don't Fragment set, a correct header checksum.</summary>
public static class Ipv4PacketWriter
{
    /// <summary>The largest payload a 16-bit total length leaves room for.</summary>
    public const int MaxPayloadLength = ushort.MaxValue - Ipv4PacketReader.HeaderLength;

    private const ushort DontFragment = 0x4000;

    /// <summary>Writes <paramref name="packet"/>.</summary>
    /// <param name="packet">The packet; both addresses must be IPv4 and the payload at most <see cref="MaxPayloadLength"/>.</param>
    /// <returns>The header followed by the payload.</returns>
    /// <exception cref="ArgumentException">The packet has an address that is not IPv4, or a payload too long to write.</exception>
    public static byte[] Write(Ipv4Packet packet)
    {
        ArgumentNullException.ThrowIfNull(packet);
        if (packet.Source.AddressFamily != AddressFamily.InterNetwork || packet.Destination.AddressFamily != AddressFamily.InterNetwork)
        {
            throw new ArgumentException("An IPv4 packet needs IPv4 addresses.", nameof(packet));
        }

        if (packet.Payload.Length > MaxPayloadLength)
        {
            throw new ArgumentException("The payload does not fit a 16-bit total length.", nameof(packet));
        }

        var bytes = new byte[Ipv4PacketReader.HeaderLength + packet.Payload.Length];
        bytes[0] = 0x45;
        BinaryPrimitives.WriteUInt16BigEndian(bytes.AsSpan(2), (ushort)bytes.Length);
        BinaryPrimitives.WriteUInt16BigEndian(bytes.AsSpan(4), packet.Identification);
        BinaryPrimitives.WriteUInt16BigEndian(bytes.AsSpan(6), DontFragment);
        bytes[8] = packet.TimeToLive;
        bytes[9] = packet.Protocol;
        packet.Source.TryWriteBytes(bytes.AsSpan(12, 4), out _);
        packet.Destination.TryWriteBytes(bytes.AsSpan(16, 4), out _);
        BinaryPrimitives.WriteUInt16BigEndian(bytes.AsSpan(10), InternetChecksum.Compute(bytes.AsSpan(0, Ipv4PacketReader.HeaderLength)));
        packet.Payload.Span.CopyTo(bytes.AsSpan(Ipv4PacketReader.HeaderLength));
        return bytes;
    }
}
