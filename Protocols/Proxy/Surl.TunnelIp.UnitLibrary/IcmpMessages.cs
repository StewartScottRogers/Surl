using System.Buffers.Binary;

namespace Surl.TunnelIp;

/// <summary>The two ICMP messages the endpoint writes (RFC 792): echo reply and port unreachable.</summary>
public static class IcmpMessages
{
    private const byte EchoReplyType = 0;
    private const byte DestinationUnreachableType = 3;
    private const byte EchoRequestType = 8;
    private const byte PortUnreachableCode = 3;
    private const int EchoHeaderLength = 8;
    private const int OriginalDatagramBytesQuoted = Ipv4PacketReader.HeaderLength + 8;

    /// <summary>Answers an ICMP message: an echo request becomes the echo reply with the same identifier, sequence and data.</summary>
    /// <param name="message">The IPv4 payload of an ICMP packet.</param>
    /// <returns>The outcome, and the reply bytes (checksum included) for an echo request.</returns>
    public static IcmpEchoAnswer AnswerEcho(ReadOnlySpan<byte> message)
    {
        if (message.Length < EchoHeaderLength)
        {
            return new IcmpEchoAnswer(IcmpEchoOutcome.Truncated, null);
        }

        if (InternetChecksum.Compute(message) != 0)
        {
            return new IcmpEchoAnswer(IcmpEchoOutcome.BadChecksum, null);
        }

        if (message[0] != EchoRequestType || message[1] != 0)
        {
            return new IcmpEchoAnswer(IcmpEchoOutcome.NotAnEchoRequest, null);
        }

        var reply = message.ToArray();
        reply[0] = EchoReplyType;
        WriteChecksum(reply);
        return new IcmpEchoAnswer(IcmpEchoOutcome.EchoReply, reply);
    }

    /// <summary>Writes the destination-unreachable, port-unreachable message for a datagram nobody listens for.</summary>
    /// <param name="offendingPacket">The whole IPv4 packet (20-byte header) that arrived; its header and first 8 payload bytes are quoted.</param>
    /// <returns>The ICMP message bytes, checksum included.</returns>
    public static byte[] WritePortUnreachable(ReadOnlySpan<byte> offendingPacket)
    {
        var quoted = offendingPacket[..Math.Min(offendingPacket.Length, OriginalDatagramBytesQuoted)];
        var message = new byte[EchoHeaderLength + quoted.Length];
        message[0] = DestinationUnreachableType;
        message[1] = PortUnreachableCode;
        quoted.CopyTo(message.AsSpan(EchoHeaderLength));
        WriteChecksum(message);
        return message;
    }

    private static void WriteChecksum(byte[] message)
    {
        message[2] = 0;
        message[3] = 0;
        BinaryPrimitives.WriteUInt16BigEndian(message.AsSpan(2), InternetChecksum.Compute(message));
    }
}
