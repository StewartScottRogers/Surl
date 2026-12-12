using System.Numerics;
using System.Security.Cryptography;
using Surl.Cryptography.BlindRsa;

namespace Surl.PrivacyPass;

/// <summary>The client's side of RFC 9578 section 6, for tests: a challenge and a token key become a <c>TokenRequest</c>, and the issuer's <c>TokenResponse</c> becomes a <c>Token</c>.</summary>
public sealed class PrivacyPassTokenRequester
{
    private readonly IPrivacyPassRandom _random;

    /// <summary>Makes a requester.</summary>
    /// <param name="random">Where the nonce, salt and blinding factor come from; a seeded source repeats a test.</param>
    public PrivacyPassTokenRequester(IPrivacyPassRandom random)
    {
        ArgumentNullException.ThrowIfNull(random);
        _random = random;
    }

    /// <summary>Starts an issuance with a fresh nonce, salt and blinding factor (RFC 9578 section 6.1).</summary>
    /// <param name="challenge">The origin's challenge; its type must be 2.</param>
    /// <param name="tokenKey">The issuer's token key.</param>
    /// <returns>The request to send and the state to finish with.</returns>
    /// <exception cref="ArgumentException">The challenge is not type 2.</exception>
    public PendingIssuance BeginIssuance(TokenChallenge challenge, TokenKey tokenKey)
    {
        ArgumentNullException.ThrowIfNull(challenge);
        ArgumentNullException.ThrowIfNull(tokenKey);
        var nonce = new byte[BlindRsaTokenFormat.HashLength];
        _random.NextBytes(nonce);
        var tokenInput = BuildTokenInput(challenge, tokenKey, nonce);
        var blinding = BlindRsaClient.Blind(BlindRsaVariant.Sha384PssDeterministic, tokenKey.PublicKey, tokenInput, new PrivacyPassRandomByteSource(_random));
        return Pend(tokenKey, tokenInput, blinding);
    }

    /// <summary>Starts an issuance with chosen secrets, to reproduce an RFC 9578 Appendix A.2 vector.</summary>
    /// <param name="challenge">The challenge; its type must be 2.</param>
    /// <param name="tokenKey">The token key.</param>
    /// <param name="nonce">32 bytes.</param>
    /// <param name="salt">48 bytes.</param>
    /// <param name="blindingInverse">The inverse of the blinding factor.</param>
    /// <returns>The request and the state.</returns>
    /// <exception cref="ArgumentException">The challenge, nonce, salt or inverse is unusable.</exception>
    public PendingIssuance BeginIssuance(TokenChallenge challenge, TokenKey tokenKey, ReadOnlySpan<byte> nonce, ReadOnlySpan<byte> salt, BigInteger blindingInverse)
    {
        ArgumentNullException.ThrowIfNull(challenge);
        ArgumentNullException.ThrowIfNull(tokenKey);
        var tokenInput = BuildTokenInput(challenge, tokenKey, nonce);
        var blinding = BlindRsaClient.Blind(BlindRsaVariant.Sha384PssDeterministic, tokenKey.PublicKey, tokenInput, salt, blindingInverse);
        return Pend(tokenKey, tokenInput, blinding);
    }

    /// <summary>Finishes the issuance (RFC 9578 section 6.3): unblinds the response and checks the signature.</summary>
    /// <param name="pending">What <c>BeginIssuance</c> returned.</param>
    /// <param name="tokenResponse">The issuer's 256-byte <c>TokenResponse</c>.</param>
    /// <param name="token">The token, or null.</param>
    /// <returns>True when the response is a valid blind signature for the request.</returns>
    public bool TryFinishIssuance(PendingIssuance pending, ReadOnlySpan<byte> tokenResponse, out Token? token)
    {
        ArgumentNullException.ThrowIfNull(pending);
        token = null;
        byte[] authenticator;
        try
        {
            authenticator = BlindRsaClient.Finalize(BlindRsaVariant.Sha384PssDeterministic, pending.TokenKey.PublicKey, pending.TokenInput, tokenResponse, pending.BlindingInverse);
        }
        catch (CryptographicException)
        {
            return false;
        }

        var input = pending.TokenInput.AsSpan();
        token = Token.Create(
            input.Slice(sizeof(ushort), BlindRsaTokenFormat.HashLength),
            input.Slice(sizeof(ushort) + BlindRsaTokenFormat.HashLength, BlindRsaTokenFormat.HashLength),
            input.Slice(sizeof(ushort) + (2 * BlindRsaTokenFormat.HashLength), BlindRsaTokenFormat.HashLength),
            authenticator);
        return true;
    }

    private static byte[] BuildTokenInput(TokenChallenge challenge, TokenKey tokenKey, ReadOnlySpan<byte> nonce)
    {
        if (challenge.TokenType != BlindRsaTokenFormat.TokenType || nonce.Length != BlindRsaTokenFormat.HashLength)
        {
            throw new ArgumentException("A type 2 challenge and a 32-byte nonce are needed.");
        }

        var tokenInput = new byte[BlindRsaTokenFormat.AuthenticatorInputLength];
        tokenInput[1] = (byte)BlindRsaTokenFormat.TokenType;
        nonce.CopyTo(tokenInput.AsSpan(sizeof(ushort)));
        challenge.ComputeDigest().CopyTo(tokenInput, sizeof(ushort) + BlindRsaTokenFormat.HashLength);
        tokenKey.KeyId.CopyTo(tokenInput.AsSpan(sizeof(ushort) + (2 * BlindRsaTokenFormat.HashLength)));
        return tokenInput;
    }

    private static PendingIssuance Pend(TokenKey tokenKey, byte[] tokenInput, BlindingResult blinding)
    {
        return new PendingIssuance(new TokenRequest(tokenKey.TruncatedKeyId, blinding.BlindedMessage), tokenInput, blinding.BlindingInverse, tokenKey);
    }
}
