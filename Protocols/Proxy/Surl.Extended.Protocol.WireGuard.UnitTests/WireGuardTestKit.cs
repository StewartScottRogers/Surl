using System.Buffers.Binary;
using System.Net;
using System.Text;
using Surl.Cryptography.Blake2s;
using Surl.Cryptography.Noise;
using Surl.Protocol.Abstractions;

namespace Surl.Extended.Protocol.WireGuard;

/// <summary>
/// Builds the bytes of whitepaper section 5.4 by hand, from the specification's field table and not from the code under
/// test: <c>mac1</c> is <c>MAC(HASH("mac1----" || Spub_m), msg_alpha)</c> and message 1 is
/// type (1), reserved (3), sender (4), ephemeral (32), encrypted static (48), encrypted timestamp (28), mac1 (16), mac2 (16).
/// The Noise payload comes from the library's initiator (BL-2705).
/// </summary>
internal static class WireGuardTestKit
{
    public static readonly DateTimeOffset Epoch = new(2026, 12, 11, 12, 0, 0, TimeSpan.Zero);

    public static byte[] Key(byte fill) => [.. Enumerable.Repeat(fill, WireGuardPeer.KeyLength)];

    /// <summary>A client: its Noise initiator towards <paramref name="responderPublicKey"/>.</summary>
    public static NoiseIkPsk2Initiator Initiator(byte privateFill, byte[] responderPublicKey, byte[]? presharedKey = null, byte ephemeralStart = 100) =>
        new(new CountingNoiseRandom(ephemeralStart), Key(privateFill), responderPublicKey, presharedKey ?? new byte[WireGuardPeer.KeyLength]);

    /// <summary>Message 1 as the whitepaper lays it out, with <c>mac1</c> keyed by <paramref name="mac1PublicKey"/>.</summary>
    public static byte[] Initiation(NoiseIkPsk2Initiator initiator, DateTimeOffset moment, uint senderIndex, byte[] mac1PublicKey)
    {
        byte[] payload = initiator.WriteInitiation(Tai64N.Encode(moment)).Message;

        return Frame(payload, senderIndex, mac1PublicKey);
    }

    public static byte[] Frame(byte[] payload, uint senderIndex, byte[] mac1PublicKey)
    {
        byte[] message = new byte[148];
        message[0] = 1; // type: handshake initiation; bytes 1 to 3 are reserved zeros
        BinaryPrimitives.WriteUInt32LittleEndian(message.AsSpan(4), senderIndex); // sender index
        payload.CopyTo(message, 8); // ephemeral (8..40), encrypted static (40..88), encrypted timestamp (88..116)
        byte[] mac1Key = Blake2s.Hash256([.. Encoding.ASCII.GetBytes("mac1----"), .. mac1PublicKey]);
        Blake2s.Mac128(mac1Key, message.AsSpan(0, 116)).CopyTo(message, 116); // mac1 over msg_alpha; mac2 (132..148) stays zero

        return message;
    }

    public static ExchangeContext Context(
        RecordingExchangeLog log,
        RecordingSurlEventPublisher events,
        IFaultPlan? faults = null,
        CancellationToken cancellationToken = default,
        DateTimeOffset? now = null,
        TimeProvider? timeProvider = null) =>
        new(
            1,
            new ListenUrl("wireguard", "127.0.0.1", 51820).WithBoundPort(51820),
            new IPEndPoint(IPAddress.Loopback, 51820),
            new IPEndPoint(IPAddress.Loopback, 40000),
            log,
            timeProvider ?? new FixedTimeProvider(now ?? Epoch),
            cancellationToken)
        {
            Events = events,
            Faults = faults ?? EmptyFaultPlan.Instance,
        };
}
