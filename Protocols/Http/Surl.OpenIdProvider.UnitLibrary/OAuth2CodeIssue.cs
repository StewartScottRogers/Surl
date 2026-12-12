namespace Surl.OpenIdProvider;

/// <summary>
/// What an authorization code is bound to when it is issued (RFC 6749 section 4.1.2, RFC 7636 section 4.4).
/// </summary>
/// <param name="ClientId">The client the code is for.</param>
/// <param name="RedirectUri">The redirect URI the authorize request named, which the exchange must repeat.</param>
/// <param name="Subject">The user who authorized.</param>
/// <param name="Scope">The scope granted, or <see langword="null"/>.</param>
/// <param name="CodeChallenge">The PKCE challenge.</param>
/// <param name="CodeChallengeMethod"><c>S256</c> or <c>plain</c>.</param>
/// <param name="Nonce">The client's <c>nonce</c> for an ID token, or <see langword="null"/>.</param>
/// <param name="AuthTime">When the user authenticated.</param>
/// <param name="UserClaims">The user's claims, by name.</param>
public sealed record OAuth2CodeIssue(
    string ClientId,
    string RedirectUri,
    string Subject,
    string? Scope,
    string CodeChallenge,
    string CodeChallengeMethod,
    string? Nonce,
    DateTimeOffset AuthTime,
    IReadOnlyDictionary<string, string> UserClaims);
