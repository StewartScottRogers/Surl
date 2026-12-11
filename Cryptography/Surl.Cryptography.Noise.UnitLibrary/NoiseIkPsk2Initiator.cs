namespace Surl.Cryptography.Noise;

/// <summary>
/// The initiator side of the handshake, for tests: it writes message 1's payload and reads message 2's
/// (whitepaper section 5.4.2 and 5.4.3). <c>surl</c> itself only answers.
/// </summary>
public sealed class NoiseIkPsk2Initiator
{
    /// <summary>The length of message 1's handshake payload: ephemeral key, encrypted static key, encrypted timestamp.</summary>
    public const int InitiationLength = 32 + (32 + NoiseAead.TagLength) + (Tai64N.Length + NoiseAead.TagLength);

    /// <summary>The length of message 2's handshake payload: ephemeral key and encrypted nothing.</summary>
    public const int ResponseLength = 32 + NoiseAead.TagLength;

    private readonly INoiseRandom random;
    private readonly byte[] staticPrivateKey;
    private readonly byte[] staticPublicKey;
    private readonly byte[] responderStaticPublicKey;
    private readonly byte[] presharedKey;
    private NoiseHandshakeState? state;
    private byte[] ephemeralPrivateKey = [];

    /// <summary>Prepares an initiator that holds its own static key, knows the responder's static public key and shares a preshared key.</summary>
    /// <exception cref="ArgumentException">A key is not 32 bytes.</exception>
    public NoiseIkPsk2Initiator(INoiseRandom random, byte[] staticPrivateKey, byte[] responderStaticPublicKey, byte[] presharedKey)
    {
        ArgumentNullException.ThrowIfNull(random);
        NoiseHandshakeState.RequireKeyLength(staticPrivateKey, nameof(staticPrivateKey));
        NoiseHandshakeState.RequireKeyLength(responderStaticPublicKey, nameof(responderStaticPublicKey));
        NoiseHandshakeState.RequireKeyLength(presharedKey, nameof(presharedKey));
        this.random = random;
        this.staticPrivateKey = [.. staticPrivateKey];
        this.responderStaticPublicKey = [.. responderStaticPublicKey];
        this.presharedKey = [.. presharedKey];
        staticPublicKey = NoiseHandshakeState.ComputePublicKey(staticPrivateKey);
    }

    /// <summary>This initiator's static public key, which the responder learns from message 1.</summary>
    public byte[] StaticPublicKey => [.. staticPublicKey];

    /// <summary>
    /// Writes message 1's payload: <c>unencrypted_ephemeral</c>, <c>encrypted_static</c> and <c>encrypted_timestamp</c>.
    /// Calling it again starts a new handshake.
    /// </summary>
    /// <param name="timestamp">The 12-byte <see cref="Tai64N"/> timestamp.</param>
    /// <exception cref="ArgumentException"><paramref name="timestamp"/> is not 12 bytes.</exception>
    public NoiseHandshakeResult WriteInitiation(ReadOnlySpan<byte> timestamp)
    {
        if (timestamp.Length != Tai64N.Length)
        {
            throw new ArgumentException($"A TAI64N timestamp is {Tai64N.Length} bytes; this is {timestamp.Length}.", nameof(timestamp));
        }

        state = null;
        ephemeralPrivateKey = new byte[NoiseHandshakeState.KeyLength];
        random.Fill(ephemeralPrivateKey);
        byte[] ephemeralPublicKey = NoiseHandshakeState.ComputePublicKey(ephemeralPrivateKey);
        NoiseHandshakeState begun = NoiseHandshakeState.Begin(responderStaticPublicKey);
        begun.MixChainingKey(ephemeralPublicKey);
        begun.MixHash(ephemeralPublicKey);
        byte[] ephemeralStatic = NoiseHandshakeState.DiffieHellman(ephemeralPrivateKey, responderStaticPublicKey);
        if (NoiseHandshakeState.IsDegenerate(ephemeralStatic))
        {
            return NoiseHandshakeResult.Failed(NoiseHandshakeStatus.DegenerateKey);
        }

        byte[] encryptedStatic = begun.EncryptAndHash(begun.MixKey(ephemeralStatic), staticPublicKey);
        byte[] staticStatic = NoiseHandshakeState.DiffieHellman(staticPrivateKey, responderStaticPublicKey);
        byte[] encryptedTimestamp = begun.EncryptAndHash(begun.MixKey(staticStatic), timestamp);
        state = begun;
        return new NoiseHandshakeResult(
            NoiseHandshakeStatus.Succeeded,
            [.. ephemeralPublicKey, .. encryptedStatic, .. encryptedTimestamp],
            null)
        {
            FinalChainingKey = begun.ChainingKey,
            FinalHash = begun.Hash,
        };
    }

    /// <summary>
    /// Reads message 2's payload and yields the transport keys: this side sends with the first key of <c>KDF2(Cr, empty)</c>.
    /// One handshake is read once; a second call needs a new <see cref="WriteInitiation"/>.
    /// </summary>
    /// <exception cref="InvalidOperationException">There is no initiation written and not yet answered.</exception>
    public NoiseHandshakeResult ReadResponse(ReadOnlySpan<byte> message)
    {
        NoiseHandshakeState current = state ?? throw new InvalidOperationException("Write an initiation before reading its response.");
        state = null;
        if (message.Length != ResponseLength)
        {
            return NoiseHandshakeResult.Failed(NoiseHandshakeStatus.WrongLength);
        }

        ReadOnlySpan<byte> responderEphemeral = message[..NoiseHandshakeState.KeyLength];
        current.MixChainingKey(responderEphemeral);
        current.MixHash(responderEphemeral);
        byte[] ephemeralEphemeral = NoiseHandshakeState.DiffieHellman(ephemeralPrivateKey, responderEphemeral);
        if (NoiseHandshakeState.IsDegenerate(ephemeralEphemeral))
        {
            return NoiseHandshakeResult.Failed(NoiseHandshakeStatus.DegenerateKey);
        }

        current.MixChainingKey(ephemeralEphemeral);
        current.MixChainingKey(NoiseHandshakeState.DiffieHellman(staticPrivateKey, responderEphemeral));
        byte[] key = current.MixPresharedKey(presharedKey);
        if (current.DecryptAndHash(key, message[NoiseHandshakeState.KeyLength..]) is null)
        {
            return NoiseHandshakeResult.Failed(NoiseHandshakeStatus.ResponseNotAuthentic);
        }

        (byte[] send, byte[] receive) = current.SplitTransportKeys();
        return new NoiseHandshakeResult(NoiseHandshakeStatus.Succeeded, [], new NoiseTransportKeys(send, receive))
        {
            FinalChainingKey = current.ChainingKey,
            FinalHash = current.Hash,
        };
    }
}
