using System.Numerics;
using System.Security.Cryptography;
using Surl.Cryptography.BlindRsa;
using Surl.Cryptography.Voprf;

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

    /// <summary>Starts a type 1 issuance with a fresh nonce and blind (RFC 9578 section 5.1).</summary>
    /// <param name="challenge">The origin's challenge; its type must be 1.</param>
    /// <param name="tokenKey">The issuer's type 1 token key.</param>
    /// <returns>The request to send and the state to finish with.</returns>
    /// <exception cref="ArgumentException">The challenge is not type 1, or the key is not a point.</exception>
    public PendingVoprfIssuance BeginVoprfIssuance(TokenChallenge challenge, VoprfTokenKey tokenKey)
    {
        var nonce = new byte[VoprfTokenFormat.HashLength];
        _random.NextBytes(nonce);

        return BeginVoprfIssuance(challenge, tokenKey, nonce, blind: null);
    }

    /// <summary>Starts a type 1 issuance with chosen secrets, to reproduce an RFC 9578 Appendix A.1 vector.</summary>
    /// <param name="challenge">The challenge; its type must be 1.</param>
    /// <param name="tokenKey">The token key.</param>
    /// <param name="nonce">32 bytes.</param>
    /// <param name="blind">The 48-byte blind scalar, or null to draw one.</param>
    /// <returns>The request and the state.</returns>
    /// <exception cref="ArgumentException">The challenge, nonce or blind is unusable.</exception>
    public PendingVoprfIssuance BeginVoprfIssuance(TokenChallenge challenge, VoprfTokenKey tokenKey, ReadOnlySpan<byte> nonce, byte[]? blind)
    {
        ArgumentNullException.ThrowIfNull(challenge);
        ArgumentNullException.ThrowIfNull(tokenKey);
        if (challenge.TokenType != VoprfTokenFormat.TokenType || nonce.Length != VoprfTokenFormat.HashLength)
        {
            throw new ArgumentException("A type 1 challenge and a 32-byte nonce are needed.");
        }

        var tokenInput = new byte[VoprfTokenFormat.AuthenticatorInputLength];
        tokenInput[1] = (byte)VoprfTokenFormat.TokenType;
        nonce.CopyTo(tokenInput.AsSpan(sizeof(ushort)));
        challenge.ComputeDigest().CopyTo(tokenInput, sizeof(ushort) + VoprfTokenFormat.HashLength);
        tokenKey.KeyId.CopyTo(tokenInput.AsSpan(sizeof(ushort) + (2 * VoprfTokenFormat.HashLength)));
        var suite = new VoprfP384Sha384(new VoprfRandomByteSource(_random));
        var blinding = blind is null ? suite.Blind(tokenInput) : suite.Blind(tokenInput, blind);
        if (!blinding.IsSuccess)
        {
            throw new ArgumentException("The blind is not a usable scalar.", nameof(blind));
        }

        var request = new VoprfTokenRequest(tokenKey.TruncatedKeyId, blinding.Value.BlindedElement);

        return new PendingVoprfIssuance(request, tokenInput, blinding.Value.Blind, blinding.Value.BlindedElement, tokenKey);
    }

    /// <summary>Finishes a type 1 issuance (RFC 9578 section 5.3): checks the proof, then unblinds the evaluated element into the authenticator.</summary>
    /// <param name="pending">What <c>BeginVoprfIssuance</c> returned.</param>
    /// <param name="tokenResponse">The issuer's 145-byte <c>TokenResponse</c>.</param>
    /// <param name="token">The token, or null.</param>
    /// <returns>True when the response is a well-formed evaluation with a proof that verifies for the key.</returns>
    public bool TryFinishVoprfIssuance(PendingVoprfIssuance pending, ReadOnlySpan<byte> tokenResponse, out VoprfToken? token)
    {
        ArgumentNullException.ThrowIfNull(pending);
        token = null;
        if (!VoprfTokenResponse.TryParse(tokenResponse, out var response))
        {
            return false;
        }

        var suite = new VoprfP384Sha384(new VoprfRandomByteSource(_random));
        var output = suite.Finalize(pending.TokenInput, pending.Blind, response!.EvaluatedElement.ToArray(), pending.BlindedElement, pending.TokenKey.EncodedKey, response.Proof);
        if (!output.IsSuccess)
        {
            return false;
        }

        var input = pending.TokenInput.AsSpan();
        token = VoprfToken.Create(
            input.Slice(sizeof(ushort), VoprfTokenFormat.HashLength),
            input.Slice(sizeof(ushort) + VoprfTokenFormat.HashLength, VoprfTokenFormat.HashLength),
            input.Slice(sizeof(ushort) + (2 * VoprfTokenFormat.HashLength), VoprfTokenFormat.HashLength),
            output.Value);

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
