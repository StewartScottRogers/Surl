namespace Surl.Jose;

/// <summary>What <see cref="Jws.Verify" /> decided about a compact JWS.</summary>
public enum JwsOutcome
{
    /// <summary>The signature verifies with the key.</summary>
    Valid,

    /// <summary>The text is not a compact JWS: not three base64url parts, or a header that is not a JSON object with a string <c>alg</c>.</summary>
    Malformed,

    /// <summary>The header names <c>alg</c> <c>none</c>: an unsecured JWS, never accepted.</summary>
    AlgorithmNone,

    /// <summary>The header names an algorithm this library does not support.</summary>
    UnsupportedAlgorithm,

    /// <summary>The header has a <c>crit</c> member, and this library understands no critical extension (RFC 7515 section 4.1.11).</summary>
    UnsupportedCriticalHeader,

    /// <summary>The algorithm needs a key of another kind than the one given (an <c>ES256</c> token against an RSA key, say).</summary>
    AlgorithmDoesNotMatchKey,

    /// <summary>The signature does not verify with the key.</summary>
    BadSignature,
}

/// <summary>The protected header of a compact JWS, as far as this library reads it.</summary>
/// <param name="Algorithm">The <c>alg</c> value, as written.</param>
/// <param name="KeyId">The <c>kid</c> value, or <see langword="null" /> when absent or not a string.</param>
/// <param name="Type">The <c>typ</c> value, or <see langword="null" /> when absent or not a string.</param>
/// <param name="HasCriticalMembers">Whether the header has a <c>crit</c> member.</param>
public sealed record JwsHeader(string Algorithm, string? KeyId, string? Type, bool HasCriticalMembers);

/// <summary>The answer <see cref="Jws.Verify" /> gives: an outcome, and what the token said when it was well formed.</summary>
/// <param name="Outcome">What was decided.</param>
/// <param name="Header">The header, or <see langword="null" /> when the token was <see cref="JwsOutcome.Malformed" />.</param>
/// <param name="Payload">The payload bytes, only when <paramref name="Outcome" /> is <see cref="JwsOutcome.Valid" />; empty otherwise, so an unverified payload is never handed out.</param>
public sealed record JwsVerification(JwsOutcome Outcome, JwsHeader? Header, byte[] Payload)
{
    /// <summary>Whether the signature verified.</summary>
    public bool IsValid => Outcome == JwsOutcome.Valid;
}
