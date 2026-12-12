using System.Security.Cryptography;
using Surl.Cryptography.BlindRsa;

namespace Surl.PrivacyPass;

/// <summary>The origin's checks on a presented token (RFC 9577 section 2.2.3, RFC 9578 section 6.4): type, key, challenge and signature. Double spending is the caller's, since it needs a store.</summary>
public sealed class PrivacyPassTokenChecker
{
    private readonly TokenKey[] _trustedKeys;

    /// <summary>Makes a checker that trusts some keys.</summary>
    /// <param name="trustedKeys">The token keys of the issuers the origin accepts.</param>
    public PrivacyPassTokenChecker(IEnumerable<TokenKey> trustedKeys)
    {
        ArgumentNullException.ThrowIfNull(trustedKeys);
        _trustedKeys = [.. trustedKeys];
    }

    /// <summary>The wording of a result in an event: <c>accepted</c>, <c>malformed</c>, <c>wrong-type</c>, <c>unknown-key</c>, <c>wrong-challenge</c> or <c>bad-signature</c>.</summary>
    /// <param name="result">The result.</param>
    /// <returns>The name.</returns>
    public static string ReasonName(TokenCheckResult result) => result switch
    {
        TokenCheckResult.Accepted => "accepted",
        TokenCheckResult.Malformed => "malformed",
        TokenCheckResult.WrongType => "wrong-type",
        TokenCheckResult.UnknownKey => "unknown-key",
        TokenCheckResult.WrongChallenge => "wrong-challenge",
        _ => "bad-signature",
    };

    /// <summary>Judges a token against the challenge the origin would send for the request.</summary>
    /// <param name="tokenBytes">The decoded token.</param>
    /// <param name="challenge">The challenge for this request.</param>
    /// <returns>The first failing check, or <see cref="TokenCheckResult.Accepted" />.</returns>
    public TokenCheckResult Check(ReadOnlySpan<byte> tokenBytes, TokenChallenge challenge)
    {
        ArgumentNullException.ThrowIfNull(challenge);
        if (!Token.TryParse(tokenBytes, out var token))
        {
            return TokenCheckResult.Malformed;
        }

        if (token!.TokenType != BlindRsaTokenFormat.TokenType)
        {
            return TokenCheckResult.WrongType;
        }

        var key = FindKey(token.TokenKeyId);
        if (key is null)
        {
            return TokenCheckResult.UnknownKey;
        }

        if (!CryptographicOperations.FixedTimeEquals(token.ChallengeDigest, challenge.ComputeDigest()))
        {
            return TokenCheckResult.WrongChallenge;
        }

        var isValid = BlindRsaVerifier.Verify(BlindRsaVariant.Sha384PssDeterministic, key.PublicKey, token.AuthenticatorInput, token.Authenticator);
        return isValid ? TokenCheckResult.Accepted : TokenCheckResult.BadSignature;
    }

    private TokenKey? FindKey(ReadOnlySpan<byte> keyId)
    {
        foreach (var key in _trustedKeys)
        {
            if (key.KeyId.SequenceEqual(keyId))
            {
                return key;
            }
        }

        return null;
    }
}
