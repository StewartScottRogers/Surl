using System.Numerics;
using Surl.Cryptography.BlindRsa;

namespace Surl.PrivacyPass;

/// <summary>The issuer's side of RFC 9578 section 6.2: checks a <c>TokenRequest</c> and answers it with a blind signature. It holds the private key and shares it with nothing.</summary>
public sealed class TokenIssuer
{
    private readonly BlindRsaPrivateKey _privateKey;

    /// <summary>Makes an issuer for a key.</summary>
    /// <param name="privateKey">A 2048-bit key with exponent 65537.</param>
    /// <exception cref="ArgumentException">The key is not 2048 bits with exponent 65537.</exception>
    public TokenIssuer(BlindRsaPrivateKey privateKey)
    {
        ArgumentNullException.ThrowIfNull(privateKey);
        _privateKey = privateKey;
        TokenKey = TokenKey.FromPublicKey(privateKey.PublicKey);
    }

    /// <summary>The public token key the issuer advertises.</summary>
    public TokenKey TokenKey { get; }

    /// <summary>Checks a request and signs its blinded message.</summary>
    /// <param name="requestBytes">The body of the POST.</param>
    /// <param name="responseBytes">The 256-byte <c>TokenResponse</c> when accepted, otherwise empty.</param>
    /// <returns>The reason for a refusal, or <see cref="IssuanceFault.None" />.</returns>
    /// <exception cref="System.Security.Cryptography.CryptographicException">The signing result failed RFC 9474's own check (an internal failure, not the peer's fault).</exception>
    public IssuanceFault Issue(ReadOnlySpan<byte> requestBytes, out byte[] responseBytes)
    {
        responseBytes = [];
        var fault = TokenRequest.TryParse(requestBytes, out var request);
        if (fault != IssuanceFault.None)
        {
            return fault;
        }

        if (request!.TruncatedTokenKeyId != TokenKey.TruncatedKeyId)
        {
            return IssuanceFault.UnknownKeyId;
        }

        var blinded = new BigInteger(request.BlindedMessage, isUnsigned: true, isBigEndian: true);
        if (blinded >= TokenKey.PublicKey.Modulus)
        {
            return IssuanceFault.BlindedMessageOutOfRange;
        }

        responseBytes = BlindRsaServer.BlindSign(_privateKey, request.BlindedMessage);
        return IssuanceFault.None;
    }
}
