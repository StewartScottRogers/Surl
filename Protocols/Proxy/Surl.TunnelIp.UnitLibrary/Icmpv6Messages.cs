using System.Buffers.Binary;
using System.Net;

namespace Surl.TunnelIp;

/// <summary>The ICMPv6 messages the endpoint and the CONNECT-IP proxy write (RFC 4443): echo reply (section 4.2) and the errors destination unreachable (3.1), time exceeded (3.3) and parameter problem (3.4).</summary>
public static class Icmpv6Messages
{
    /// <summary>The smallest MTU an IPv6 link has (RFC 8200 section 5); an error message is cut to fit it (RFC 4443 section 2.4).</summary>
    public const int MinimumMtu = 1280;

    /// <summary>Destination unreachable, code 1: communication with the destination is administratively prohibited (RFC 4443 section 3.1).</summary>
    public const byte AdministrativelyProhibitedCode = 1;

    /// <summary>Destination unreachable, code 3: address unreachable (RFC 4443 section 3.1).</summary>
    public const byte AddressUnreachableCode = 3;

    /// <summary>Destination unreachable, code 4: port unreachable (RFC 4443 section 3.1).</summary>
    public const byte PortUnreachableCode = 4;

    private const byte DestinationUnreachableType = 1;
    private const byte TimeExceededType = 3;
    private const byte ParameterProblemType = 4;
    private const byte UnrecognizedNextHeaderCode = 1;
    private const byte EchoRequestType = 128;
    private const byte EchoReplyType = 129;
    private const int EchoHeaderLength = 8;
    private const int ChecksumOffset = 2;

    /// <summary>Answers an ICMPv6 message: an echo request becomes the echo reply with the same identifier, sequence and data.</summary>
    /// <param name="message">The IPv6 payload of an ICMPv6 packet.</param>
    /// <param name="requester">The packet's source address, which the reply goes to.</param>
    /// <param name="self">The packet's destination address, which the reply comes from.</param>
    /// <returns>The outcome, and the reply bytes (checksum included) for an echo request.</returns>
    /// <exception cref="ArgumentException">The two addresses are not both IPv6 (a caller's bug; the endpoint passes the ones it read).</exception>
    public static IcmpEchoAnswer AnswerEcho(ReadOnlySpan<byte> message, IPAddress requester, IPAddress self)
    {
        ArgumentNullException.ThrowIfNull(requester);
        ArgumentNullException.ThrowIfNull(self);
        if (message.Length < EchoHeaderLength)
        {
            return new IcmpEchoAnswer(IcmpEchoOutcome.Truncated, null);
        }

        if (TransportPseudoHeader.Checksum(Ipv6NextHeaders.Icmpv6, requester, self, message) != 0)
        {
            return new IcmpEchoAnswer(IcmpEchoOutcome.BadChecksum, null);
        }

        if (message[0] != EchoRequestType || message[1] != 0)
        {
            return new IcmpEchoAnswer(IcmpEchoOutcome.NotAnEchoRequest, null);
        }

        var reply = message.ToArray();
        reply[0] = EchoReplyType;
        WriteChecksum(reply, self, requester);
        return new IcmpEchoAnswer(IcmpEchoOutcome.EchoReply, reply);
    }

    /// <summary>Writes the destination-unreachable, port-unreachable message for a datagram nobody listens for.</summary>
    /// <param name="offendingPacket">The whole IPv6 packet that arrived; as much of it as keeps the error packet within 1,280 bytes is quoted.</param>
    /// <param name="requester">The offending packet's source address, which the error goes to.</param>
    /// <param name="self">The offending packet's destination address, which the error comes from.</param>
    /// <returns>The ICMPv6 message bytes, checksum included.</returns>
    public static byte[] WritePortUnreachable(ReadOnlySpan<byte> offendingPacket, IPAddress requester, IPAddress self) =>
        WriteDestinationUnreachable(PortUnreachableCode, offendingPacket, requester, self);

    /// <summary>Writes a destination unreachable message (RFC 4443 section 3.1) with the given code.</summary>
    /// <param name="code">The code, such as <see cref="AdministrativelyProhibitedCode"/> or <see cref="PortUnreachableCode"/>.</param>
    /// <param name="offendingPacket">The whole IPv6 packet that provoked it; as much as keeps the error packet within 1,280 bytes is quoted.</param>
    /// <param name="requester">The offending packet's source address, which the error goes to.</param>
    /// <param name="self">The address the error comes from.</param>
    /// <returns>The ICMPv6 message bytes, checksum included.</returns>
    public static byte[] WriteDestinationUnreachable(byte code, ReadOnlySpan<byte> offendingPacket, IPAddress requester, IPAddress self) =>
        WriteError(DestinationUnreachableType, code, 0, offendingPacket, requester, self);

    /// <summary>Writes a time exceeded message, code 0: hop limit exceeded in transit (RFC 4443 section 3.3).</summary>
    /// <param name="offendingPacket">The whole IPv6 packet that provoked it.</param>
    /// <param name="requester">The offending packet's source address, which the error goes to.</param>
    /// <param name="self">The address the error comes from.</param>
    /// <returns>The ICMPv6 message bytes, checksum included.</returns>
    public static byte[] WriteHopLimitExceeded(ReadOnlySpan<byte> offendingPacket, IPAddress requester, IPAddress self) =>
        WriteError(TimeExceededType, 0, 0, offendingPacket, requester, self);

    /// <summary>Writes a parameter problem message, code 1: unrecognized Next Header type (RFC 4443 section 3.4, RFC 8200 section 4).</summary>
    /// <param name="pointer">The offset in the offending packet of the field at fault; 6 for the Next Header field of the base header.</param>
    /// <param name="offendingPacket">The whole IPv6 packet that provoked it.</param>
    /// <param name="requester">The offending packet's source address, which the error goes to.</param>
    /// <param name="self">The address the error comes from.</param>
    /// <returns>The ICMPv6 message bytes, checksum included.</returns>
    public static byte[] WriteUnrecognizedNextHeader(uint pointer, ReadOnlySpan<byte> offendingPacket, IPAddress requester, IPAddress self) =>
        WriteError(ParameterProblemType, UnrecognizedNextHeaderCode, pointer, offendingPacket, requester, self);

    private static byte[] WriteError(byte type, byte code, uint pointer, ReadOnlySpan<byte> offendingPacket, IPAddress requester, IPAddress self)
    {
        var quoted = offendingPacket[..Math.Min(offendingPacket.Length, MinimumMtu - Ipv6PacketReader.HeaderLength - EchoHeaderLength)];
        var message = new byte[EchoHeaderLength + quoted.Length];
        message[0] = type;
        message[1] = code;
        BinaryPrimitives.WriteUInt32BigEndian(message.AsSpan(4), pointer);
        quoted.CopyTo(message.AsSpan(EchoHeaderLength));
        WriteChecksum(message, self, requester);
        return message;
    }
    private static void WriteChecksum(byte[] message, IPAddress source, IPAddress destination)
    {
        message[ChecksumOffset] = 0;
        message[ChecksumOffset + 1] = 0;
        BinaryPrimitives.WriteUInt16BigEndian(message.AsSpan(ChecksumOffset), TransportPseudoHeader.Checksum(Ipv6NextHeaders.Icmpv6, source, destination, message));
    }
}
