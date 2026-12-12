namespace Surl.Cryptography.Noise;

/// <summary>How one step of the handshake ended. Every failure is a status; none is an exception.</summary>
public enum NoiseHandshakeStatus
{
    /// <summary>The step completed.</summary>
    Succeeded = 0,

    /// <summary>The message is not the length this step reads.</summary>
    WrongLength,

    /// <summary>A Diffie-Hellman result was all zeros: the peer sent a low-order public key.</summary>
    DegenerateKey,

    /// <summary>The initiator's encrypted static key did not authenticate: the initiator used another responder public key, or the message was altered.</summary>
    StaticKeyNotAuthentic,

    /// <summary>The initiator's encrypted timestamp did not authenticate: the message was altered.</summary>
    TimestampNotAuthentic,

    /// <summary>The response's <c>encrypted_nothing</c> did not authenticate: the preshared key or a static key differs, or the message was altered.</summary>
    ResponseNotAuthentic,
}
