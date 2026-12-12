using System.Buffers.Binary;
using Surl.TunnelIp;

namespace Surl.Extended.Protocol.Masque;

/// <summary>The ICMP error messages a CONNECT-IP tunnel answers with (RFC 792): destination unreachable and time exceeded.</summary>
internal static class MasqueIcmpErrors
{
    /// <summary>Destination unreachable, code 1: host unreachable.</summary>
    public const byte HostUnreachable = 1;

    /// <summary>Destination unreachable, code 2: protocol unreachable.</summary>
    public const byte ProtocolUnreachable = 2;

    /// <summary>Destination unreachable, code 3: port unreachable.</summary>
    public const byte PortUnreachable = 3;

    /// <summary>Destination unreachable, code 13: communication administratively prohibited (RFC 1812 section 5.2.7.1).</summary>
    public const byte AdministrativelyProhibited = 13;

    private const byte DestinationUnreachableType = 3;
    private const byte TimeExceededType = 11;
    private const int HeaderLength = 8;
    private const int QuotedLength = Ipv4PacketReader.HeaderLength + 8;

    /// <summary>Writes a destination unreachable message.</summary>
    /// <param name="code">One of this class's codes.</param>
    /// <param name="offendingPacket">The IPv4 packet that provoked it; its header and first 8 payload bytes are quoted.</param>
    /// <returns>The ICMP message, checksum included.</returns>
    public static byte[] DestinationUnreachable(byte code, ReadOnlySpan<byte> offendingPacket) => Write(DestinationUnreachableType, code, offendingPacket);

    /// <summary>Writes a time exceeded message, code 0: time to live exceeded in transit.</summary>
    /// <param name="offendingPacket">The IPv4 packet that provoked it.</param>
    /// <returns>The ICMP message, checksum included.</returns>
    public static byte[] TimeExceeded(ReadOnlySpan<byte> offendingPacket) => Write(TimeExceededType, 0, offendingPacket);

    private static byte[] Write(byte type, byte code, ReadOnlySpan<byte> offendingPacket)
    {
        var quoted = offendingPacket[..Math.Min(offendingPacket.Length, QuotedLength)];
        var message = new byte[HeaderLength + quoted.Length];
        message[0] = type;
        message[1] = code;
        quoted.CopyTo(message.AsSpan(HeaderLength));
        BinaryPrimitives.WriteUInt16BigEndian(message.AsSpan(2), InternetChecksum.Compute(message));
        return message;
    }
}
