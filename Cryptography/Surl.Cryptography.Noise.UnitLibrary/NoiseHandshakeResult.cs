namespace Surl.Cryptography.Noise;

/// <summary>What a handshake step that writes or finishes a message returns.</summary>
/// <param name="Status">How the step ended.</param>
/// <param name="Message">The payload written (empty when the step only reads, or failed).</param>
/// <param name="TransportKeys">The transport keys once the handshake is finished; <see langword="null"/> before that and on failure.</param>
public sealed record NoiseHandshakeResult(NoiseHandshakeStatus Status, byte[] Message, NoiseTransportKeys? TransportKeys)
{
    /// <summary>The chaining key after the last handshake equation, before the transport keys are split from it; empty on failure.</summary>
    internal byte[] FinalChainingKey { get; init; } = [];

    /// <summary>The handshake hash after the last handshake equation; empty on failure.</summary>
    internal byte[] FinalHash { get; init; } = [];

    internal static NoiseHandshakeResult Failed(NoiseHandshakeStatus status) => new(status, [], null);
}
