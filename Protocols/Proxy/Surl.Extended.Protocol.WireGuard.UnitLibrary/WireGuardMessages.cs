using System.Buffers.Binary;
using System.Security.Cryptography;
using System.Text;
using Surl.Cryptography.Blake2s;

namespace Surl.Extended.Protocol.WireGuard;

/// <summary>
/// The framing around the Noise payloads (whitepaper sections 5.4.2, 5.4.3 and 5.4.4): the message type, the three reserved
/// zero bytes, the sender and receiver index, and <c>mac1</c> and <c>mac2</c>. The Noise payload itself is
/// <c>Surl.Cryptography.Noise</c>'s.
/// </summary>
internal static class WireGuardMessages
{
    public const byte InitiationType = 1;
    public const byte ResponseType = 2;
    public const byte CookieReplyType = 3;
    public const byte TransportType = 4;

    /// <summary>Type and reserved (4), sender index (4), ephemeral (32), encrypted static (48), encrypted timestamp (28), mac1 (16), mac2 (16).</summary>
    public const int InitiationLength = 148;

    /// <summary>Type and reserved (4), sender index (4), receiver index (4), ephemeral (32), encrypted nothing (16), mac1 (16), mac2 (16).</summary>
    public const int ResponseLength = 92;

    /// <summary>Type and reserved (4), receiver index (4), nonce (24), encrypted cookie (32).</summary>
    public const int CookieReplyLength = 64;

    /// <summary>Type and reserved (4), receiver index (4), counter (8): what comes before a transport message's ciphertext.</summary>
    public const int TransportHeaderLength = 16;

    /// <summary>A transport message with an empty packet - a keepalive - is its header and the 16-byte tag.</summary>
    public const int MinimumTransportLength = TransportHeaderLength + WireGuardAead.TagLength;

    /// <summary>Where <c>mac2</c> starts in an initiation; <c>mac1</c> is the 16 bytes before it.</summary>
    public const int InitiationMac2Offset = 132;

    private const int IndexOffset = 4;
    private const int CounterOffset = 8;
    private const int CookieReplyNonceOffset = 8;
    private const int InitiationPayloadOffset = 8;
    private const int InitiationMac1Offset = 116;
    private const int ResponseReceiverOffset = 8;
    private const int ResponsePayloadOffset = 12;
    private const int ResponseMac1Offset = 60;
    private const int ReservedLength = 3;

    private static readonly byte[] Mac1Label = Encoding.ASCII.GetBytes("mac1----");

    /// <summary><c>HASH("mac1----" || public_key)</c>: the key of <c>mac1</c> on a message to the owner of <paramref name="publicKey"/>.</summary>
    public static byte[] Mac1Key(ReadOnlySpan<byte> publicKey) => Blake2s.Hash256([.. Mac1Label, .. publicKey]);

    /// <summary>
    /// Says why <paramref name="datagram"/> is not an initiation this peer should read, or <see langword="null"/> when its
    /// length, type, reserved bytes and <c>mac1</c> are all right.
    /// </summary>
    public static WireGuardInitiationOutcome? RejectInitiationFrame(ReadOnlySpan<byte> datagram, byte[] ownMac1Key)
    {
        if (datagram.Length != InitiationLength)
        {
            return WireGuardInitiationOutcome.WrongLength;
        }

        if (datagram[0] != InitiationType || !datagram.Slice(1, ReservedLength).SequenceEqual(new byte[ReservedLength]))
        {
            return WireGuardInitiationOutcome.NotAnInitiation;
        }

        byte[] expected = Blake2s.Mac128(ownMac1Key, datagram[..InitiationMac1Offset]);
        bool isMac1Right = CryptographicOperations.FixedTimeEquals(expected, datagram.Slice(InitiationMac1Offset, Blake2s.MacLength));

        return isMac1Right ? null : WireGuardInitiationOutcome.BadMac1;
    }

    /// <summary>The initiator's sender index, which the response names as its receiver index.</summary>
    public static uint SenderIndexOf(ReadOnlySpan<byte> initiation) => BinaryPrimitives.ReadUInt32LittleEndian(initiation[IndexOffset..]);

    /// <summary>The 108-byte Noise payload of an initiation.</summary>
    public static ReadOnlySpan<byte> InitiationPayloadOf(ReadOnlySpan<byte> initiation) =>
        initiation.Slice(InitiationPayloadOffset, InitiationMac1Offset - InitiationPayloadOffset);

    /// <summary>Frames a 48-byte Noise response payload as message 2, with <c>mac1</c> under the initiator's public key and a zero <c>mac2</c>.</summary>
    public static byte[] BuildResponse(uint senderIndex, uint receiverIndex, ReadOnlySpan<byte> noisePayload, ReadOnlySpan<byte> initiatorPublicKey)
    {
        byte[] response = new byte[ResponseLength];
        response[0] = ResponseType;
        BinaryPrimitives.WriteUInt32LittleEndian(response.AsSpan(IndexOffset), senderIndex);
        BinaryPrimitives.WriteUInt32LittleEndian(response.AsSpan(ResponseReceiverOffset), receiverIndex);
        noisePayload.CopyTo(response.AsSpan(ResponsePayloadOffset));
        Blake2s.Mac128(Mac1Key(initiatorPublicKey), response.AsSpan(0, ResponseMac1Offset)).CopyTo(response, ResponseMac1Offset);

        return response;
    }

    /// <summary>The 16 bytes of <c>mac1</c> in an initiation.</summary>
    public static ReadOnlySpan<byte> Mac1Of(ReadOnlySpan<byte> initiation) => initiation.Slice(InitiationMac1Offset, Blake2s.MacLength);

    /// <summary>Frames a cookie reply (whitepaper section 5.4.7): type 3, the receiver index, the 24-byte nonce and the 32-byte sealed cookie.</summary>
    public static byte[] BuildCookieReply(uint receiverIndex, ReadOnlySpan<byte> nonce, ReadOnlySpan<byte> encryptedCookie)
    {
        byte[] reply = new byte[CookieReplyLength];
        reply[0] = CookieReplyType;
        BinaryPrimitives.WriteUInt32LittleEndian(reply.AsSpan(IndexOffset), receiverIndex);
        nonce.CopyTo(reply.AsSpan(CookieReplyNonceOffset));
        encryptedCookie.CopyTo(reply.AsSpan(CookieReplyNonceOffset + WireGuardAead.ExtendedNonceLength));

        return reply;
    }

    /// <summary>Whether <paramref name="datagram"/> is long enough for a transport message and its type and reserved bytes are right.</summary>
    public static bool IsTransportFrame(ReadOnlySpan<byte> datagram) =>
        datagram.Length >= MinimumTransportLength
        && datagram[0] == TransportType
        && datagram.Slice(1, ReservedLength).SequenceEqual(new byte[ReservedLength]);

    /// <summary>The index the sender gave the receiving peer's session: the receiver index of a transport message.</summary>
    public static uint ReceiverIndexOf(ReadOnlySpan<byte> transport) => BinaryPrimitives.ReadUInt32LittleEndian(transport[IndexOffset..]);

    /// <summary>The 64-bit counter that is the nonce of a transport message.</summary>
    public static ulong CounterOf(ReadOnlySpan<byte> transport) => BinaryPrimitives.ReadUInt64LittleEndian(transport[CounterOffset..]);

    /// <summary>The sealed packet of a transport message: everything after the header.</summary>
    public static ReadOnlySpan<byte> TransportPayloadOf(ReadOnlySpan<byte> transport) => transport[TransportHeaderLength..];

    /// <summary>Frames a type 4 transport message from a sealed packet.</summary>
    public static byte[] BuildTransport(uint receiverIndex, ulong counter, ReadOnlySpan<byte> sealedPacket)
    {
        byte[] message = new byte[TransportHeaderLength + sealedPacket.Length];
        message[0] = TransportType;
        BinaryPrimitives.WriteUInt32LittleEndian(message.AsSpan(IndexOffset), receiverIndex);
        BinaryPrimitives.WriteUInt64LittleEndian(message.AsSpan(CounterOffset), counter);
        sealedPacket.CopyTo(message.AsSpan(TransportHeaderLength));

        return message;
    }
}
