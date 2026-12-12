using System.Numerics;
using System.Security.Cryptography;
using Surl.Cryptography.BlindRsa;

namespace Surl.PrivacyPass;

/// <summary>
/// The token key of token type 2: a 2048-bit RSA public key as the DER SubjectPublicKeyInfo of RFC 9578 section 6.5 (algorithm
/// id-RSASSA-PSS, parameters SHA-384, MGF1 with SHA-384, salt length 48), and its key ID, the SHA-256 of that encoding.
/// Only the exponent 65537 is accepted, so the encoding has one fixed length (342 bytes).
/// </summary>
public sealed class TokenKey
{
    private const int EncodedLength = 342;

    private const int ExponentSuffixLength = 5;

    private static ReadOnlySpan<byte> EncodingPrefix =>
    [
        0x30, 0x82, 0x01, 0x52, 0x30, 0x3d, 0x06, 0x09, 0x2a, 0x86, 0x48, 0x86,
        0xf7, 0x0d, 0x01, 0x01, 0x0a, 0x30, 0x30, 0xa0, 0x0d, 0x30, 0x0b, 0x06,
        0x09, 0x60, 0x86, 0x48, 0x01, 0x65, 0x03, 0x04, 0x02, 0x02, 0xa1, 0x1a,
        0x30, 0x18, 0x06, 0x09, 0x2a, 0x86, 0x48, 0x86, 0xf7, 0x0d, 0x01, 0x01,
        0x08, 0x30, 0x0b, 0x06, 0x09, 0x60, 0x86, 0x48, 0x01, 0x65, 0x03, 0x04,
        0x02, 0x02, 0xa2, 0x03, 0x02, 0x01, 0x30, 0x03, 0x82, 0x01, 0x0f, 0x00,
        0x30, 0x82, 0x01, 0x0a, 0x02, 0x82, 0x01, 0x01, 0x00,
    ];

    private static ReadOnlySpan<byte> EncodingSuffix => [0x02, 0x03, 0x01, 0x00, 0x01];

    private readonly byte[] _encoded;

    private readonly byte[] _keyId;

    private TokenKey(BlindRsaPublicKey publicKey, byte[] encoded)
    {
        PublicKey = publicKey;
        _encoded = encoded;
        _keyId = SHA256.HashData(encoded);
    }

    /// <summary>The RSA public key.</summary>
    public BlindRsaPublicKey PublicKey { get; }

    /// <summary>The key ID (<c>token_key_id</c>): the SHA-256 of <see cref="Encode" />, 32 bytes.</summary>
    public ReadOnlySpan<byte> KeyId => _keyId;

    /// <summary>The last byte of the key ID, which a <c>TokenRequest</c> carries as <c>truncated_token_key_id</c>.</summary>
    public byte TruncatedKeyId => _keyId[^1];

    /// <summary>Makes the token key of a public key.</summary>
    /// <param name="publicKey">A 2048-bit key with exponent 65537.</param>
    /// <returns>The token key.</returns>
    /// <exception cref="ArgumentNullException">The key is null.</exception>
    /// <exception cref="ArgumentException">The modulus is not 2048 bits or the exponent is not 65537.</exception>
    public static TokenKey FromPublicKey(BlindRsaPublicKey publicKey)
    {
        ArgumentNullException.ThrowIfNull(publicKey);
        if (publicKey.ModulusBits != BlindRsaTokenFormat.ModulusBits || publicKey.Exponent != BlindRsaTokenFormat.PublicExponent)
        {
            throw new ArgumentException("A token type 2 key has a 2048-bit modulus and the exponent 65537.", nameof(publicKey));
        }

        var encoded = new byte[EncodedLength];
        EncodingPrefix.CopyTo(encoded);
        publicKey.Modulus.TryWriteBytes(encoded.AsSpan(EncodingPrefix.Length, BlindRsaTokenFormat.AuthenticatorLength), out _, isUnsigned: true, isBigEndian: true);
        EncodingSuffix.CopyTo(encoded.AsSpan(EncodedLength - ExponentSuffixLength));
        return new TokenKey(publicKey, encoded);
    }

    /// <summary>Reads a token key from its SubjectPublicKeyInfo, accepting only the exact encoding <see cref="Encode" /> writes.</summary>
    /// <param name="subjectPublicKeyInfo">The DER bytes.</param>
    /// <param name="key">The key, or null.</param>
    /// <returns>True when the bytes are a token type 2 key.</returns>
    public static bool TryDecode(ReadOnlySpan<byte> subjectPublicKeyInfo, out TokenKey? key)
    {
        key = null;
        if (subjectPublicKeyInfo.Length != EncodedLength || !subjectPublicKeyInfo.StartsWith(EncodingPrefix) || !subjectPublicKeyInfo.EndsWith(EncodingSuffix))
        {
            return false;
        }

        var modulusBytes = subjectPublicKeyInfo.Slice(EncodingPrefix.Length, BlindRsaTokenFormat.AuthenticatorLength);
        if (modulusBytes[0] < 0x80 || (modulusBytes[^1] & 1) == 0)
        {
            return false;
        }

        var modulus = new BigInteger(modulusBytes, isUnsigned: true, isBigEndian: true);
        key = new TokenKey(new BlindRsaPublicKey(modulus, BlindRsaTokenFormat.PublicExponent), subjectPublicKeyInfo.ToArray());
        return true;
    }

    /// <summary>The DER SubjectPublicKeyInfo, 342 bytes.</summary>
    /// <returns>A copy of the encoding.</returns>
    public byte[] Encode() => (byte[])_encoded.Clone();

    /// <summary>The encoding as base64url with padding, as the <c>token-key</c> parameter and the directory write it.</summary>
    /// <returns>The text.</returns>
    public string EncodeBase64Url() => Base64UrlPadded.Encode(_encoded);
}
