namespace Surl.Cryptography.Noise;

/// <summary>
/// An initiation the responder has read. When <see cref="Status"/> is <see cref="NoiseHandshakeStatus.Succeeded"/> it holds the
/// initiator's static public key and timestamp, and <see cref="Respond"/> writes the answer.
/// </summary>
public sealed class NoiseInitiationResult
{
    private readonly NoiseHandshakeState? state;
    private readonly INoiseRandom? random;
    private readonly byte[] initiatorEphemeralPublicKey;
    private bool isAnswered;

    internal NoiseInitiationResult(
        NoiseHandshakeState state, INoiseRandom random, byte[] initiatorEphemeralPublicKey, byte[] initiatorStaticPublicKey, byte[] timestamp)
    {
        Status = NoiseHandshakeStatus.Succeeded;
        this.state = state;
        this.random = random;
        this.initiatorEphemeralPublicKey = initiatorEphemeralPublicKey;
        InitiatorStaticPublicKey = initiatorStaticPublicKey;
        Timestamp = timestamp;
    }

    private NoiseInitiationResult(NoiseHandshakeStatus status)
    {
        Status = status;
        initiatorEphemeralPublicKey = [];
        InitiatorStaticPublicKey = [];
        Timestamp = [];
    }

    /// <summary>How reading the initiation ended.</summary>
    public NoiseHandshakeStatus Status { get; }

    /// <summary>The initiator's static public key, to look up among the allowed peers; empty on failure.</summary>
    public byte[] InitiatorStaticPublicKey { get; }

    /// <summary>The initiator's 12-byte <see cref="Tai64N"/> timestamp, for the replay rule; empty on failure.</summary>
    public byte[] Timestamp { get; }

    /// <summary>The chaining key after the initiation's equations (<c>Ci</c>); empty on failure.</summary>
    internal byte[] ChainingKey => state?.ChainingKey ?? [];

    /// <summary>The handshake hash after the initiation's equations (<c>Hi</c>); empty on failure.</summary>
    internal byte[] Hash => state?.Hash ?? [];

    internal static NoiseInitiationResult Failed(NoiseHandshakeStatus status) => new(status);

    /// <summary>
    /// Writes message 2's payload (<c>unencrypted_ephemeral</c>, <c>encrypted_nothing</c>) under <paramref name="presharedKey"/>
    /// (32 zero bytes when the peer has none) and yields the transport keys: this side sends with the second key of
    /// <c>KDF2(Cr, empty)</c>. It answers once.
    /// </summary>
    /// <exception cref="ArgumentException"><paramref name="presharedKey"/> is not 32 bytes.</exception>
    /// <exception cref="InvalidOperationException">The initiation failed, or has been answered already.</exception>
    public NoiseHandshakeResult Respond(byte[] presharedKey)
    {
        NoiseHandshakeState.RequireKeyLength(presharedKey, nameof(presharedKey));
        if (state is null || isAnswered)
        {
            throw new InvalidOperationException("Only an initiation that was read successfully can be answered, and only once.");
        }

        isAnswered = true;
        byte[] ephemeralPrivateKey = new byte[NoiseHandshakeState.KeyLength];
        random!.Fill(ephemeralPrivateKey);
        byte[] ephemeralPublicKey = NoiseHandshakeState.ComputePublicKey(ephemeralPrivateKey);
        state.MixChainingKey(ephemeralPublicKey);
        state.MixHash(ephemeralPublicKey);

        // Both peers' public keys were multiplied by a private key already in ReadInitiation and gave a non-zero result,
        // so neither is a low-order point and these two products cannot be all zeros.
        state.MixChainingKey(NoiseHandshakeState.DiffieHellman(ephemeralPrivateKey, initiatorEphemeralPublicKey));
        state.MixChainingKey(NoiseHandshakeState.DiffieHellman(ephemeralPrivateKey, InitiatorStaticPublicKey));
        byte[] encryptedNothing = state.EncryptAndHash(state.MixPresharedKey(presharedKey), []);
        (byte[] receive, byte[] send) = state.SplitTransportKeys();
        return new NoiseHandshakeResult(
            NoiseHandshakeStatus.Succeeded,
            [.. ephemeralPublicKey, .. encryptedNothing],
            new NoiseTransportKeys(send, receive))
        {
            FinalChainingKey = state.ChainingKey,
            FinalHash = state.Hash,
        };
    }
}
