using System.Buffers.Binary;

namespace Surl.PrivacyPass;

/// <summary>
/// The 354-byte <c>Token</c> of token type 2 (RFC 9577 section 2.2.1, RFC 9578 section 6.3): <c>token_type</c>, <c>nonce</c>,
/// <c>challenge_digest</c>, <c>token_key_id</c> and the 256-byte <c>authenticator</c>.
/// </summary>
public sealed class Token
{
    private readonly byte[] _bytes;

    private Token(byte[] bytes)
    {
        _bytes = bytes;
    }

    /// <summary>The <c>token_type</c> field as written; the checker refuses any but 2.</summary>
    public ushort TokenType => BinaryPrimitives.ReadUInt16BigEndian(_bytes);

    /// <summary>The client's 32-byte <c>nonce</c>.</summary>
    public ReadOnlySpan<byte> Nonce => _bytes.AsSpan(sizeof(ushort), BlindRsaTokenFormat.HashLength);

    /// <summary>The 32-byte <c>challenge_digest</c>.</summary>
    public ReadOnlySpan<byte> ChallengeDigest => _bytes.AsSpan(sizeof(ushort) + BlindRsaTokenFormat.HashLength, BlindRsaTokenFormat.HashLength);

    /// <summary>The 32-byte <c>token_key_id</c>.</summary>
    public ReadOnlySpan<byte> TokenKeyId => _bytes.AsSpan(sizeof(ushort) + (2 * BlindRsaTokenFormat.HashLength), BlindRsaTokenFormat.HashLength);

    /// <summary>The 256-byte <c>authenticator</c>, the signature.</summary>
    public ReadOnlySpan<byte> Authenticator => _bytes.AsSpan(BlindRsaTokenFormat.AuthenticatorInputLength);

    /// <summary>The <c>AuthenticatorInput</c>: everything before the authenticator, which the signature covers.</summary>
    public ReadOnlySpan<byte> AuthenticatorInput => _bytes.AsSpan(0, BlindRsaTokenFormat.AuthenticatorInputLength);

    /// <summary>Assembles a token from its fields.</summary>
    /// <param name="nonce">32 bytes.</param>
    /// <param name="challengeDigest">32 bytes.</param>
    /// <param name="tokenKeyId">32 bytes.</param>
    /// <param name="authenticator">256 bytes.</param>
    /// <returns>The token, with <c>token_type</c> 2.</returns>
    /// <exception cref="ArgumentException">A field has the wrong length.</exception>
    public static Token Create(ReadOnlySpan<byte> nonce, ReadOnlySpan<byte> challengeDigest, ReadOnlySpan<byte> tokenKeyId, ReadOnlySpan<byte> authenticator)
    {
        if (nonce.Length != BlindRsaTokenFormat.HashLength || challengeDigest.Length != BlindRsaTokenFormat.HashLength
            || tokenKeyId.Length != BlindRsaTokenFormat.HashLength || authenticator.Length != BlindRsaTokenFormat.AuthenticatorLength)
        {
            throw new ArgumentException("A token has a 32-byte nonce, challenge digest and key ID and a 256-byte authenticator.");
        }

        var bytes = new byte[BlindRsaTokenFormat.TokenLength];
        BinaryPrimitives.WriteUInt16BigEndian(bytes, BlindRsaTokenFormat.TokenType);
        nonce.CopyTo(bytes.AsSpan(sizeof(ushort)));
        challengeDigest.CopyTo(bytes.AsSpan(sizeof(ushort) + BlindRsaTokenFormat.HashLength));
        tokenKeyId.CopyTo(bytes.AsSpan(sizeof(ushort) + (2 * BlindRsaTokenFormat.HashLength)));
        authenticator.CopyTo(bytes.AsSpan(BlindRsaTokenFormat.AuthenticatorInputLength));
        return new Token(bytes);
    }

    /// <summary>Reads a token of exactly 354 bytes; the type is not judged here.</summary>
    /// <param name="bytes">The token bytes.</param>
    /// <param name="token">The token, or null.</param>
    /// <returns>True when the length is 354.</returns>
    public static bool TryParse(ReadOnlySpan<byte> bytes, out Token? token)
    {
        token = bytes.Length == BlindRsaTokenFormat.TokenLength ? new Token(bytes.ToArray()) : null;
        return token is not null;
    }

    /// <summary>Writes the token.</summary>
    /// <returns>354 bytes.</returns>
    public byte[] Encode() => (byte[])_bytes.Clone();
}
