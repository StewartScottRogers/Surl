namespace Surl.PrivacyPass;

/// <summary>
/// The sizes and the type number of Privacy Pass token type 2, "Blind RSA (2048-bit)": RFC 9578 section 8.2.2 gives
/// <c>Nk</c> 256 and <c>Nid</c> 32, and section 6 the layouts of <c>TokenRequest</c>, <c>TokenResponse</c> and <c>Token</c>.
/// </summary>
public static class BlindRsaTokenFormat
{
    /// <summary>The <c>token_type</c> of token type 2 (<c>0x0002</c>).</summary>
    public const ushort TokenType = 0x0002;

    /// <summary>The length of the token key's RSA modulus in bytes, and so of <c>blinded_msg</c>, <c>blind_sig</c> and <c>authenticator</c> (<c>Nk</c>).</summary>
    public const int AuthenticatorLength = 256;

    /// <summary>The length of <c>nonce</c>, <c>challenge_digest</c> and <c>token_key_id</c> in bytes (each 32).</summary>
    public const int HashLength = 32;

    /// <summary>The length of a <c>Token</c>: <c>token_type</c>, <c>nonce</c>, <c>challenge_digest</c>, <c>token_key_id</c> and <c>authenticator</c>.</summary>
    public const int TokenLength = sizeof(ushort) + (3 * HashLength) + AuthenticatorLength;

    /// <summary>The length of the <c>AuthenticatorInput</c>: a <c>Token</c> without its <c>authenticator</c>.</summary>
    public const int AuthenticatorInputLength = TokenLength - AuthenticatorLength;

    /// <summary>The length of a <c>TokenRequest</c>: <c>token_type</c>, <c>truncated_token_key_id</c> (one byte) and <c>blinded_msg</c>.</summary>
    public const int TokenRequestLength = sizeof(ushort) + sizeof(byte) + AuthenticatorLength;

    /// <summary>The length of a <c>TokenResponse</c>: the <c>blind_sig</c>.</summary>
    public const int TokenResponseLength = AuthenticatorLength;

    /// <summary>The modulus length in bits of the only token key this library accepts.</summary>
    public const int ModulusBits = 2048;

    /// <summary>The public exponent of the only token key this library accepts (65537), the one <c>BlindRsaKeyGenerator</c> makes.</summary>
    public const int PublicExponent = 65537;
}
