namespace Surl.PrivacyPass;

/// <summary>Why an issuer refuses a <c>TokenRequest</c> (ADR-0224 decision 5); RFC 9578 section 6.2 answers each with HTTP 422.</summary>
public enum IssuanceFault
{
    /// <summary>The request was accepted.</summary>
    None,

    /// <summary>The request is not exactly 259 bytes.</summary>
    TruncatedRequest,

    /// <summary>The <c>token_type</c> is not 2.</summary>
    UnsupportedType,

    /// <summary>The <c>truncated_token_key_id</c> is not the last byte of the issuer key's ID.</summary>
    UnknownKeyId,

    /// <summary>The <c>blinded_msg</c> is not smaller than the modulus.</summary>
    BlindedMessageOutOfRange,
}
