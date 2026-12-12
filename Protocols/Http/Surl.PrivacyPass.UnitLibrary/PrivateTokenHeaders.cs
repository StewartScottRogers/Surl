using System.Globalization;

namespace Surl.PrivacyPass;

/// <summary>The <c>PrivateToken</c> HTTP authentication scheme of RFC 9577 section 2: the <c>WWW-Authenticate</c> challenge and the <c>Authorization</c> credentials.</summary>
public static class PrivateTokenHeaders
{
    /// <summary>The scheme name.</summary>
    public const string Scheme = "PrivateToken";

    private const int MaximumChallengeBytes = 65_540;

    private const int MaximumTokenKeyBytes = 1024;

    /// <summary>Writes the <c>WWW-Authenticate</c> field value of a challenge: <c>PrivateToken challenge="...", token-key="..."</c>, base64url with padding, in quotes, and <c>max-age</c> after them when given.</summary>
    /// <param name="challenge">The challenge.</param>
    /// <param name="tokenKey">The token key.</param>
    /// <param name="maxAgeSeconds">The optional <c>max-age</c>, 0 or more.</param>
    /// <returns>The field value.</returns>
    /// <exception cref="ArgumentOutOfRangeException">The max-age is negative.</exception>
    public static string FormatChallenge(TokenChallenge challenge, TokenKey tokenKey, int? maxAgeSeconds = null)
    {
        ArgumentNullException.ThrowIfNull(challenge);
        ArgumentNullException.ThrowIfNull(tokenKey);
        var field = $"{Scheme} challenge=\"{Base64UrlPadded.Encode(challenge.Encode())}\", token-key=\"{tokenKey.EncodeBase64Url()}\"";
        if (maxAgeSeconds is null)
        {
            return field;
        }

        ArgumentOutOfRangeException.ThrowIfNegative(maxAgeSeconds.Value);
        return field + $", max-age=\"{maxAgeSeconds.Value.ToString(CultureInfo.InvariantCulture)}\"";
    }

    /// <summary>Writes the <c>WWW-Authenticate</c> field value of a type 1 challenge: <c>PrivateToken challenge="...", token-key="..."</c>.</summary>
    /// <param name="challenge">The challenge.</param>
    /// <param name="tokenKey">The type 1 token key.</param>
    /// <returns>The field value.</returns>
    public static string FormatChallenge(TokenChallenge challenge, VoprfTokenKey tokenKey)
    {
        ArgumentNullException.ThrowIfNull(challenge);
        ArgumentNullException.ThrowIfNull(tokenKey);

        return $"{Scheme} challenge=\"{Base64UrlPadded.Encode(challenge.Encode())}\", token-key=\"{tokenKey.EncodeBase64Url()}\"";
    }

    /// <summary>Writes the <c>Authorization</c> field value of a type 1 token: <c>PrivateToken token="..."</c>.</summary>
    /// <param name="token">The token.</param>
    /// <returns>The field value.</returns>
    public static string FormatAuthorization(VoprfToken token)
    {
        ArgumentNullException.ThrowIfNull(token);

        return $"{Scheme} token=\"{Base64UrlPadded.Encode(token.Encode())}\"";
    }

    /// <summary>Writes the <c>Authorization</c> field value of a token: <c>PrivateToken token="..."</c>.</summary>
    /// <param name="token">The token.</param>
    /// <returns>The field value.</returns>
    public static string FormatAuthorization(Token token)
    {
        ArgumentNullException.ThrowIfNull(token);
        return $"{Scheme} token=\"{Base64UrlPadded.Encode(token.Encode())}\"";
    }

    /// <summary>Reads the <c>PrivateToken</c> challenges of a <c>WWW-Authenticate</c> field value, skipping other schemes and ignoring unknown parameters.</summary>
    /// <param name="fieldValue">The value, up to 16 KiB.</param>
    /// <returns>The challenges in order; empty when the field is malformed or has none. A challenge without a readable <c>challenge</c> parameter is left out.</returns>
    public static IReadOnlyList<PrivateTokenChallengeParameters> ReadChallenges(string fieldValue)
    {
        ArgumentNullException.ThrowIfNull(fieldValue);
        var challenges = new List<PrivateTokenChallengeParameters>();
        foreach (var challenge in AuthenticationFieldParser.Parse(fieldValue) ?? [])
        {
            var parameters = ReadParameters(challenge);
            if (parameters is not null)
            {
                challenges.Add(parameters);
            }
        }

        return challenges;
    }

    /// <summary>Reads the token out of an <c>Authorization</c> field value: scheme <c>PrivateToken</c> (any case) with a <c>token</c> parameter of base64url, padded or not.</summary>
    /// <param name="fieldValue">The value, up to 16 KiB.</param>
    /// <param name="tokenBytes">The decoded bytes (at most 354), or empty.</param>
    /// <returns>True when a token parameter was found and decoded; its length is judged by the checker.</returns>
    public static bool TryReadAuthorization(string fieldValue, out byte[] tokenBytes)
    {
        ArgumentNullException.ThrowIfNull(fieldValue);
        tokenBytes = [];
        var credentials = AuthenticationFieldParser.Parse(fieldValue)?.FirstOrDefault();
        var token = credentials is not null && string.Equals(credentials.Scheme, Scheme, StringComparison.OrdinalIgnoreCase) ? credentials.Find("token") : null;
        return token is not null && Base64UrlPadded.TryDecode(token, BlindRsaTokenFormat.TokenLength + 1, out tokenBytes);
    }

    private static PrivateTokenChallengeParameters? ReadParameters(AuthenticationChallenge challenge)
    {
        var challengeText = string.Equals(challenge.Scheme, Scheme, StringComparison.OrdinalIgnoreCase) ? challenge.Find("challenge") : null;
        if (challengeText is null || !Base64UrlPadded.TryDecode(challengeText, MaximumChallengeBytes, out var challengeBytes))
        {
            return null;
        }

        var tokenKeyText = challenge.Find("token-key");
        byte[]? tokenKey = null;
        if (tokenKeyText is not null && Base64UrlPadded.TryDecode(tokenKeyText, MaximumTokenKeyBytes, out var decodedKey))
        {
            tokenKey = decodedKey;
        }

        var hasMaxAge = int.TryParse(challenge.Find("max-age"), NumberStyles.None, CultureInfo.InvariantCulture, out var maxAge);
        return new PrivateTokenChallengeParameters(challengeBytes, tokenKey, hasMaxAge ? maxAge : null);
    }
}
