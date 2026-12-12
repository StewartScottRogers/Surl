namespace Surl.Cryptography.Noise;

/// <summary>
/// The responder side of the handshake, which is what <c>surl</c> runs (whitepaper section 5.4.2 and 5.4.3):
/// <see cref="ReadInitiation"/> reads message 1's payload, then <see cref="NoiseInitiationResult.Respond"/> writes message 2's.
/// </summary>
public sealed class NoiseIkPsk2Responder
{
    private readonly INoiseRandom random;
    private readonly byte[] staticPrivateKey;
    private readonly byte[] staticPublicKey;

    /// <summary>Prepares a responder that holds its own static key.</summary>
    /// <exception cref="ArgumentException">The key is not 32 bytes.</exception>
    public NoiseIkPsk2Responder(INoiseRandom random, byte[] staticPrivateKey)
    {
        ArgumentNullException.ThrowIfNull(random);
        NoiseHandshakeState.RequireKeyLength(staticPrivateKey, nameof(staticPrivateKey));
        this.random = random;
        this.staticPrivateKey = [.. staticPrivateKey];
        staticPublicKey = NoiseHandshakeState.ComputePublicKey(staticPrivateKey);
    }

    /// <summary>This responder's static public key, which an initiator must know.</summary>
    public byte[] StaticPublicKey => [.. staticPublicKey];

    /// <summary>
    /// Reads message 1's payload: decrypts the initiator's static key and timestamp. Nothing is decided here about
    /// whether that initiator is allowed or its timestamp fresh; that is the caller's, before it calls
    /// <see cref="NoiseInitiationResult.Respond"/>.
    /// </summary>
    public NoiseInitiationResult ReadInitiation(ReadOnlySpan<byte> message)
    {
        if (message.Length != NoiseIkPsk2Initiator.InitiationLength)
        {
            return NoiseInitiationResult.Failed(NoiseHandshakeStatus.WrongLength);
        }

        NoiseHandshakeState state = NoiseHandshakeState.Begin(staticPublicKey);
        byte[] initiatorEphemeral = message[..NoiseHandshakeState.KeyLength].ToArray();
        state.MixChainingKey(initiatorEphemeral);
        state.MixHash(initiatorEphemeral);
        byte[] ephemeralStatic = NoiseHandshakeState.DiffieHellman(staticPrivateKey, initiatorEphemeral);
        if (NoiseHandshakeState.IsDegenerate(ephemeralStatic))
        {
            return NoiseInitiationResult.Failed(NoiseHandshakeStatus.DegenerateKey);
        }

        int staticEnd = NoiseHandshakeState.KeyLength + NoiseHandshakeState.KeyLength + NoiseAead.TagLength;
        byte[]? initiatorStatic = state.DecryptAndHash(state.MixKey(ephemeralStatic), message[NoiseHandshakeState.KeyLength..staticEnd]);
        if (initiatorStatic is null)
        {
            return NoiseInitiationResult.Failed(NoiseHandshakeStatus.StaticKeyNotAuthentic);
        }

        byte[] staticStatic = NoiseHandshakeState.DiffieHellman(staticPrivateKey, initiatorStatic);
        if (NoiseHandshakeState.IsDegenerate(staticStatic))
        {
            return NoiseInitiationResult.Failed(NoiseHandshakeStatus.DegenerateKey);
        }

        byte[]? timestamp = state.DecryptAndHash(state.MixKey(staticStatic), message[staticEnd..]);
        if (timestamp is null)
        {
            return NoiseInitiationResult.Failed(NoiseHandshakeStatus.TimestampNotAuthentic);
        }

        return new NoiseInitiationResult(state, random, initiatorEphemeral, initiatorStatic, timestamp);
    }
}
