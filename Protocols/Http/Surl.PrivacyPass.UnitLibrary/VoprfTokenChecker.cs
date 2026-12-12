using System.Security.Cryptography;
using Surl.Cryptography.Voprf;

namespace Surl.PrivacyPass;

/// <summary>
/// The origin's checks on a presented type 1 token (RFC 9577 section 2.2.3, RFC 9578 section 5.4): type, key, challenge and the VOPRF output.
/// A type 1 token is verified only with the issuer's secret key, so this checker holds it. Double spending is the caller's.
/// </summary>
public sealed class VoprfTokenChecker
{
    private readonly VoprfIssuerKey _key;

    private readonly VoprfP384Sha384 _suite = new(new SystemRandomByteSource());

    /// <summary>Makes a checker for the one issuer key it trusts.</summary>
    /// <param name="key">The issuer's key.</param>
    public VoprfTokenChecker(VoprfIssuerKey key)
    {
        ArgumentNullException.ThrowIfNull(key);
        _key = key;
    }

    /// <summary>Judges a token against the challenge the origin would send for the request.</summary>
    /// <param name="tokenBytes">The decoded token.</param>
    /// <param name="challenge">The challenge for this request.</param>
    /// <returns>The first failing check, or <see cref="TokenCheckResult.Accepted" />.</returns>
    public TokenCheckResult Check(ReadOnlySpan<byte> tokenBytes, TokenChallenge challenge)
    {
        ArgumentNullException.ThrowIfNull(challenge);
        if (!VoprfToken.TryParse(tokenBytes, out var token))
        {
            return TokenCheckResult.Malformed;
        }

        if (token!.TokenType != VoprfTokenFormat.TokenType)
        {
            return TokenCheckResult.WrongType;
        }

        if (!token.TokenKeyId.SequenceEqual(_key.PublicKey.KeyId))
        {
            return TokenCheckResult.UnknownKey;
        }

        if (!CryptographicOperations.FixedTimeEquals(token.ChallengeDigest, challenge.ComputeDigest()))
        {
            return TokenCheckResult.WrongChallenge;
        }

        var output = _suite.Evaluate(_key.SecretKey, token.AuthenticatorInput).Value!;

        return CryptographicOperations.FixedTimeEquals(output, token.Authenticator) ? TokenCheckResult.Accepted : TokenCheckResult.BadSignature;
    }
}
