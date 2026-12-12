namespace Surl.PrivacyPass;

/// <summary>
/// The sizes and the type number of Privacy Pass token type 1, "VOPRF(P-384, SHA-384)": RFC 9578 section 8.2.1 gives <c>Nk</c> 48 and
/// <c>Nid</c> 32, section 5 the layouts of <c>TokenRequest</c>, <c>TokenResponse</c> and <c>Token</c>, and RFC 9497 section 4.4 <c>Ne</c> 49
/// and <c>Ns</c> 48.
/// </summary>
public static class VoprfTokenFormat
{
    /// <summary>The <c>token_type</c> of token type 1 (<c>0x0001</c>).</summary>
    public const ushort TokenType = 0x0001;

    /// <summary>The length of a serialized element (<c>Ne</c>): <c>blinded_msg</c>, <c>evaluate_msg</c> and the token key.</summary>
    public const int ElementLength = 49;

    /// <summary>The length of a serialized scalar (<c>Ns</c>).</summary>
    public const int ScalarLength = 48;

    /// <summary>The length of the <c>authenticator</c> (<c>Nk</c>).</summary>
    public const int AuthenticatorLength = 48;

    /// <summary>The length of <c>nonce</c>, <c>challenge_digest</c> and <c>token_key_id</c> in bytes (each 32).</summary>
    public const int HashLength = 32;

    /// <summary>The length of the token input a client blinds: <c>token_type</c>, <c>nonce</c>, <c>challenge_digest</c> and <c>token_key_id</c>.</summary>
    public const int AuthenticatorInputLength = sizeof(ushort) + (3 * HashLength);

    /// <summary>The length of a <c>Token</c>.</summary>
    public const int TokenLength = AuthenticatorInputLength + AuthenticatorLength;

    /// <summary>The length of a <c>TokenRequest</c>: <c>token_type</c>, <c>truncated_token_key_id</c> (one byte) and <c>blinded_msg</c>.</summary>
    public const int TokenRequestLength = sizeof(ushort) + sizeof(byte) + ElementLength;

    /// <summary>The length of a <c>TokenResponse</c>: <c>evaluate_msg</c> and the two-scalar <c>evaluate_proof</c>.</summary>
    public const int TokenResponseLength = ElementLength + (2 * ScalarLength);

    /// <summary>The info string RFC 9578 section 5.5 gives <c>DeriveKeyPair</c>.</summary>
    internal static ReadOnlySpan<byte> KeyDerivationInfo => "PrivacyPass"u8;
}
