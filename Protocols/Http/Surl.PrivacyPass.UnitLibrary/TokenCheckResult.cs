namespace Surl.PrivacyPass;

/// <summary>What an origin concludes about a presented token, in the order the checks run (ADR-0224 decision 4).</summary>
public enum TokenCheckResult
{
    /// <summary>Every check passed.</summary>
    Accepted,

    /// <summary>The bytes are not a 354-byte token.</summary>
    Malformed,

    /// <summary>The <c>token_type</c> is not 2.</summary>
    WrongType,

    /// <summary>The <c>token_key_id</c> is not the ID of a trusted key.</summary>
    UnknownKey,

    /// <summary>The <c>challenge_digest</c> is not the digest of the challenge this origin sent.</summary>
    WrongChallenge,

    /// <summary>The authenticator is not a valid signature.</summary>
    BadSignature,
}
