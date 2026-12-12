using System.Security.Cryptography;
using System.Text;

namespace Surl.PrivacyPass;

/// <summary>
/// Builds the challenge a chosen path gets (ADR-0224 decision 4): a function of the issuer name, the path and the host, with no
/// randomness and no stored state, so an origin recomputes the challenge to check a token and two paths never share one.
/// </summary>
public static class TokenChallengeBuilder
{
    /// <summary>The longest server name accepted (the longest DNS name, 253, and a port).</summary>
    public const int MaximumServerNameLength = 260;

    /// <summary>Builds the token type 2 challenge for a path.</summary>
    /// <param name="issuerName">The issuer's authority (host and optional port), for <c>issuer_name</c>; lower-cased.</param>
    /// <param name="path">The request path; its SHA-256 is the <c>redemption_context</c>.</param>
    /// <param name="host">The request's authority, for <c>origin_info</c>; lower-cased, kept with its port as RFC 9577 section 2.1.1.1 names an origin; empty gives an empty <c>origin_info</c>.</param>
    /// <param name="challenge">The challenge, or null when a name is not a server name.</param>
    /// <returns>True when both names are valid server names (no userinfo, no path, ASCII, bounded).</returns>
    public static bool TryBuild(string issuerName, string path, string host, out TokenChallenge? challenge) =>
        TryBuild(BlindRsaTokenFormat.TokenType, issuerName, path, host, out challenge);

    /// <summary>Builds the challenge of a token type for a path.</summary>
    /// <param name="tokenType">The <c>token_type</c> the challenge asks for.</param>
    /// <param name="issuerName">The issuer's authority (host and optional port), for <c>issuer_name</c>; lower-cased.</param>
    /// <param name="path">The request path; its SHA-256 is the <c>redemption_context</c>.</param>
    /// <param name="host">The request's authority, for <c>origin_info</c>.</param>
    /// <param name="challenge">The challenge, or null when a name is not a server name.</param>
    /// <returns>True when both names are valid server names.</returns>
    public static bool TryBuild(ushort tokenType, string issuerName, string path, string host, out TokenChallenge? challenge)
    {
        ArgumentNullException.ThrowIfNull(issuerName);
        ArgumentNullException.ThrowIfNull(path);
        ArgumentNullException.ThrowIfNull(host);
        challenge = null;
        var issuer = issuerName.ToLowerInvariant();
        var origin = host.ToLowerInvariant();
        if (!IsServerName(issuer) || (origin.Length > 0 && !IsServerName(origin)))
        {
            return false;
        }

        var redemptionContext = SHA256.HashData(Encoding.UTF8.GetBytes(path));
        challenge = new TokenChallenge(tokenType, issuer, redemptionContext, origin);
        return true;
    }

    private static bool IsServerName(string name)
    {
        return name.Length is >= 1 and <= MaximumServerNameLength && name.All(IsServerNameCharacter);
    }

    private static bool IsServerNameCharacter(char character)
    {
        return (char.IsAsciiLetterOrDigit(character) && !char.IsAsciiLetterUpper(character)) || character is '.' or '-' or ':' or '[' or ']' or '_';
    }
}
