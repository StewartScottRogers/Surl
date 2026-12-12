namespace Surl.ObliviousHttp;

/// <summary>What opening an encapsulated request found (ADR-0215 decision 5); the gateway maps each failure to RFC 9458 section 5.2's answer.</summary>
public enum OhttpOpenOutcome
{
    /// <summary>The request opened and its Binary HTTP message decoded.</summary>
    Opened = 0,

    /// <summary>The key identifier is not the gateway's key (RFC 9458 section 4.3 step 1a).</summary>
    UnknownKeyId,

    /// <summary>The KEM, KDF or AEAD is not one the key configuration lists (section 4.3 step 1b).</summary>
    UnsupportedSuite,

    /// <summary>The message is shorter than the header and the encapsulated key.</summary>
    TruncatedMessage,

    /// <summary>The HPKE open failed: a wrong key, tampered bytes, a ciphertext shorter than a tag, or an unusable encapsulated key.</summary>
    OpenFailed,

    /// <summary>The request opened but is not a valid Binary HTTP request message.</summary>
    MalformedBinaryHttp,

    /// <summary>The message is larger than the limit (no sealer), or the Binary HTTP it holds is (a sealer, so the answer is encapsulated).</summary>
    TooLarge,
}
