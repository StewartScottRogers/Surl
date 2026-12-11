using Surl.Cryptography.Curve25519;

namespace Surl.Cryptography.Noise;

/// <summary>Returns the byte strings it was given, one per call, so a handshake is repeatable.</summary>
internal sealed class FixedNoiseRandom(params byte[][] values) : INoiseRandom
{
    private readonly Queue<byte[]> queue = new(values);

    public void Fill(Span<byte> destination) => queue.Dequeue().CopyTo(destination);
}

/// <summary>The fixed keys, timestamp and constructors the handshake tests share.</summary>
internal static class NoiseTestSupport
{
    internal static readonly byte[] InitiatorStaticPrivate = Pattern(0x10);
    internal static readonly byte[] ResponderStaticPrivate = Pattern(0x20);
    internal static readonly byte[] InitiatorEphemeralPrivate = Pattern(0x30);
    internal static readonly byte[] ResponderEphemeralPrivate = Pattern(0x40);
    internal static readonly byte[] PresharedKey = Pattern(0x50);
    internal static readonly byte[] ZeroKey = new byte[32];

    internal static readonly byte[] Timestamp = Tai64N.Encode(new DateTimeOffset(2026, 12, 11, 20, 30, 15, TimeSpan.Zero));

    internal static byte[] InitiatorStaticPublic => PublicKey(InitiatorStaticPrivate);

    internal static byte[] ResponderStaticPublic => PublicKey(ResponderStaticPrivate);

    internal static byte[] Pattern(byte first)
    {
        byte[] bytes = new byte[32];
        for (int index = 0; index < bytes.Length; index++)
        {
            bytes[index] = (byte)(first + index);
        }

        return bytes;
    }

    internal static byte[] PublicKey(byte[] privateKey)
    {
        byte[] publicKey = new byte[32];
        X25519.ComputePublicKey(privateKey, publicKey);
        return publicKey;
    }

    internal static NoiseIkPsk2Initiator NewInitiator(byte[]? presharedKey = null, byte[]? responderStaticPublic = null) =>
        new(new FixedNoiseRandom(InitiatorEphemeralPrivate), InitiatorStaticPrivate, responderStaticPublic ?? ResponderStaticPublic, presharedKey ?? PresharedKey);

    internal static NoiseIkPsk2Responder NewResponder() =>
        new(new FixedNoiseRandom(ResponderEphemeralPrivate), ResponderStaticPrivate);
}
