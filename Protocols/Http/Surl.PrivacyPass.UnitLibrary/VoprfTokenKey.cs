using System.Security.Cryptography;

namespace Surl.PrivacyPass;

/// <summary>
/// The token key of token type 1: the issuer's VOPRF public key <c>pkI</c> as the 49-byte compressed point RFC 9578 section 8.2.1 names,
/// and its key ID, the SHA-256 of that encoding (section 5.5).
/// </summary>
public sealed class VoprfTokenKey
{
    private readonly byte[] _encoded;

    private readonly byte[] _keyId;

    private VoprfTokenKey(byte[] encoded)
    {
        _encoded = encoded;
        _keyId = SHA256.HashData(encoded);
    }

    /// <summary>The key ID (<c>token_key_id</c>), 32 bytes.</summary>
    public ReadOnlySpan<byte> KeyId => _keyId;

    /// <summary>The last byte of the key ID, which a <c>TokenRequest</c> carries as <c>truncated_token_key_id</c>.</summary>
    public byte TruncatedKeyId => _keyId[^1];

    /// <summary>The key's encoding, 49 bytes.</summary>
    public ReadOnlySpan<byte> EncodedKey => _encoded;

    /// <summary>Reads a token key from its encoding. Only the length and the compressed-point prefix are judged here; the point itself is judged when it is used.</summary>
    /// <param name="encoded">The 49 bytes.</param>
    /// <param name="key">The key, or null.</param>
    /// <returns>True when the bytes could be a compressed P-384 point.</returns>
    public static bool TryDecode(ReadOnlySpan<byte> encoded, out VoprfTokenKey? key)
    {
        var plausible = encoded.Length == VoprfTokenFormat.ElementLength && encoded[0] is 0x02 or 0x03;
        key = plausible ? new VoprfTokenKey(encoded.ToArray()) : null;

        return plausible;
    }

    internal static VoprfTokenKey FromValidPublicKey(byte[] encoded) => new(encoded);

    /// <summary>The encoding as base64url with padding, as the <c>token-key</c> parameter and the directory write it.</summary>
    /// <returns>The text.</returns>
    public string EncodeBase64Url() => Base64UrlPadded.Encode(_encoded);
}
