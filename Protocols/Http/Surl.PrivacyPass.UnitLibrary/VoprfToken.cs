using System.Buffers.Binary;

namespace Surl.PrivacyPass;

/// <summary>
/// The 146-byte <c>Token</c> of token type 1 (RFC 9577 section 2.2.1, RFC 9578 section 5.3): <c>token_type</c>, <c>nonce</c>,
/// <c>challenge_digest</c>, <c>token_key_id</c> and the 48-byte <c>authenticator</c>.
/// </summary>
public sealed class VoprfToken
{
    private readonly byte[] _bytes;

    private VoprfToken(byte[] bytes)
    {
        _bytes = bytes;
    }

    /// <summary>The <c>token_type</c> field as written; the checker refuses any but 1.</summary>
    public ushort TokenType => BinaryPrimitives.ReadUInt16BigEndian(_bytes);

    /// <summary>The client's 32-byte <c>nonce</c>.</summary>
    public ReadOnlySpan<byte> Nonce => _bytes.AsSpan(sizeof(ushort), VoprfTokenFormat.HashLength);

    /// <summary>The 32-byte <c>challenge_digest</c>.</summary>
    public ReadOnlySpan<byte> ChallengeDigest => _bytes.AsSpan(sizeof(ushort) + VoprfTokenFormat.HashLength, VoprfTokenFormat.HashLength);

    /// <summary>The 32-byte <c>token_key_id</c>.</summary>
    public ReadOnlySpan<byte> TokenKeyId => _bytes.AsSpan(sizeof(ushort) + (2 * VoprfTokenFormat.HashLength), VoprfTokenFormat.HashLength);

    /// <summary>The 48-byte <c>authenticator</c>, the VOPRF output.</summary>
    public ReadOnlySpan<byte> Authenticator => _bytes.AsSpan(VoprfTokenFormat.AuthenticatorInputLength);

    /// <summary>The token input: everything before the authenticator, which the VOPRF evaluates.</summary>
    public ReadOnlySpan<byte> AuthenticatorInput => _bytes.AsSpan(0, VoprfTokenFormat.AuthenticatorInputLength);

    /// <summary>Assembles a token from its fields.</summary>
    /// <param name="nonce">32 bytes.</param>
    /// <param name="challengeDigest">32 bytes.</param>
    /// <param name="tokenKeyId">32 bytes.</param>
    /// <param name="authenticator">48 bytes.</param>
    /// <returns>The token, with <c>token_type</c> 1.</returns>
    /// <exception cref="ArgumentException">A field has the wrong length.</exception>
    public static VoprfToken Create(ReadOnlySpan<byte> nonce, ReadOnlySpan<byte> challengeDigest, ReadOnlySpan<byte> tokenKeyId, ReadOnlySpan<byte> authenticator)
    {
        if (nonce.Length != VoprfTokenFormat.HashLength || challengeDigest.Length != VoprfTokenFormat.HashLength
            || tokenKeyId.Length != VoprfTokenFormat.HashLength || authenticator.Length != VoprfTokenFormat.AuthenticatorLength)
        {
            throw new ArgumentException("A type 1 token has a 32-byte nonce, challenge digest and key ID and a 48-byte authenticator.");
        }

        var bytes = new byte[VoprfTokenFormat.TokenLength];
        BinaryPrimitives.WriteUInt16BigEndian(bytes, VoprfTokenFormat.TokenType);
        nonce.CopyTo(bytes.AsSpan(sizeof(ushort)));
        challengeDigest.CopyTo(bytes.AsSpan(sizeof(ushort) + VoprfTokenFormat.HashLength));
        tokenKeyId.CopyTo(bytes.AsSpan(sizeof(ushort) + (2 * VoprfTokenFormat.HashLength)));
        authenticator.CopyTo(bytes.AsSpan(VoprfTokenFormat.AuthenticatorInputLength));

        return new VoprfToken(bytes);
    }

    /// <summary>Reads a token of exactly 146 bytes; the type is not judged here.</summary>
    /// <param name="bytes">The token bytes.</param>
    /// <param name="token">The token, or null.</param>
    /// <returns>True when the length is 146.</returns>
    public static bool TryParse(ReadOnlySpan<byte> bytes, out VoprfToken? token)
    {
        token = bytes.Length == VoprfTokenFormat.TokenLength ? new VoprfToken(bytes.ToArray()) : null;

        return token is not null;
    }

    /// <summary>Writes the token.</summary>
    /// <returns>146 bytes.</returns>
    public byte[] Encode() => (byte[])_bytes.Clone();
}
