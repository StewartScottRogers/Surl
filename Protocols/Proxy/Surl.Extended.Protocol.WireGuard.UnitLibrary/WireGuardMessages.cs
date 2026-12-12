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

    /// <summary>Type and reserved (4), sender index (4), ephemeral (32), encrypted static (48), encrypted timestamp (28), mac1 (16), mac2 (16).</summary>
    public const int InitiationLength = 148;

    /// <summary>Type and reserved (4), sender index (4), receiver index (4), ephemeral (32), encrypted nothing (16), mac1 (16), mac2 (16).</summary>
    public const int ResponseLength = 92;

    private const int IndexOffset = 4;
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
}
