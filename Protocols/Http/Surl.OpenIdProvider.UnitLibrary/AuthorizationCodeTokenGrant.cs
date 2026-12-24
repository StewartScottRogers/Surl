using Surl.Jose;

namespace Surl.OpenIdProvider;

/// <summary>
/// The token endpoint's authorization code grant (RFC 6749 section 4.1.3, RFC 7636 section 4.6; ADR-0211, decision 5). The client
/// is already authenticated; this checks the code, the redirect URI and the PKCE verifier, issues the access token, and, for the
/// scope <c>openid</c>, an ID token. Nothing it returns for a refusal names the code, the verifier or the redirect URI.
/// </summary>
/// <param name="codes">The codes issued by the authorize endpoint.</param>
/// <param name="tokens">The book access tokens are issued into.</param>
/// <param name="accessTokenIssuer">Signs JWT access tokens; <see langword="null"/> for opaque ones.</param>
/// <param name="idTokenIssuer">Signs ID tokens.</param>
/// <param name="tokenLifetimeSeconds">The access token's lifetime, which the ID token shares.</param>
/// <param name="refreshTokens">When given, each exchange also issues a refresh token into this book.</param>
internal sealed class AuthorizationCodeTokenGrant(
    OAuth2CodeBook codes,
    OAuth2TokenBook tokens,
    OAuth2JwtIssuer? accessTokenIssuer,
    OAuth2JwtIssuer idTokenIssuer,
    int tokenLifetimeSeconds,
    OAuth2RefreshTokenBook? refreshTokens = null)
{
    private static readonly string[] ProfileClaims = ["name", "given_name", "family_name", "preferred_username", "locale"];
    private static readonly string[] EmailClaims = ["email", "email_verified"];

    /// <summary>
    /// The key that signs ID tokens, which the JWK Set must publish.
    /// </summary>
    public OAuth2JwtIssuer IdTokenIssuer => idTokenIssuer;

    /// <summary>
    /// Exchanges a code for tokens.
    /// </summary>
    /// <param name="clientId">The authenticated client.</param>
    /// <param name="form">The token request's parameters.</param>
    /// <param name="issuer">The issuer, or <see langword="null"/> when none is known.</param>
    /// <param name="keys">The keys the access token and the refresh token are bound to by the request's DPoP proof (RFC 9449 section 5).</param>
    /// <param name="exchangeId">The exchange of the token request, which each book change names; <see langword="null"/> when none is given.</param>
    /// <returns>The tokens, or why not.</returns>
    public AuthorizationCodeOutcome Exchange(string clientId, Dictionary<string, string> form, string? issuer, DpopTokenKeys keys, long? exchangeId)
    {
        if (!form.TryGetValue("code", out var code) || !form.TryGetValue("redirect_uri", out var redirectUri)
            || !form.TryGetValue("code_verifier", out var verifier))
        {
            return AuthorizationCodeOutcome.Refused(OAuth2Error.InvalidRequest);
        }

        if (issuer is null)
        {
            return AuthorizationCodeOutcome.NoIssuer;
        }

        var redemption = codes.Redeem(code, clientId, exchangeId);
        if (redemption.Outcome == OAuth2CodeRedemptionOutcome.Reused)
        {
            RevokeAll(redemption.TokenIdsToRevoke, exchangeId);
        }

        return redemption.Outcome == OAuth2CodeRedemptionOutcome.Redeemed && Proves(redemption.Code!, redirectUri, verifier)
            ? Issue(issuer, redemption.CodeId!, redemption.Code!, keys, exchangeId)
            : AuthorizationCodeOutcome.Refused(OAuth2Error.InvalidGrant);
    }

    private static bool Proves(OAuth2CodeIssue bound, string redirectUri, string verifier) =>
        bound.RedirectUri == redirectUri
        && Pkce.IsWellFormed(verifier)
        && Pkce.Verifies(verifier, bound.CodeChallenge, bound.CodeChallengeMethod);

    private void RevokeAll(IReadOnlyList<string> tokenIds, long? exchangeId)
    {
        foreach (var tokenId in tokenIds)
        {
            tokens.Revoke(tokenId, exchangeId);
        }
    }

    private AuthorizationCodeOutcome Issue(string issuer, string codeId, OAuth2CodeIssue bound, DpopTokenKeys keys, long? exchangeId)
    {
        var token = accessTokenIssuer is null
            ? tokens.Issue(bound.ClientId, bound.Subject, bound.Scope, tokenLifetimeSeconds, keys.Access, exchangeId)
            : tokens.Seed(
                accessTokenIssuer.IssueAccessToken(issuer, bound.ClientId, bound.Subject, bound.Scope, tokenLifetimeSeconds, keys.Access),
                bound.ClientId, bound.Subject, bound.Scope, tokenLifetimeSeconds, keys.Access, exchangeId);
        codes.AttachToken(codeId, token.Id);

        var idToken = OAuth2Scope.IncludesOpenId(bound.Scope)
            ? idTokenIssuer.IssueIdToken(new OAuth2IdTokenRequest(
                issuer, bound.ClientId, bound.Subject, bound.AuthTime, tokenLifetimeSeconds, bound.Nonce, token.Value, ClaimsFor(bound)))
            : null;

        return new AuthorizationCodeOutcome(null, false, token, idToken, refreshTokens?.Issue(bound.ClientId, bound.Subject, bound.Scope, keys.Refresh, exchangeId).Value);
    }

    private static Dictionary<string, string> ClaimsFor(OAuth2CodeIssue bound)
    {
        var scopes = bound.Scope!.Split(' ');
        var allowed = new List<string>();
        if (scopes.Contains("profile", StringComparer.Ordinal))
        {
            allowed.AddRange(ProfileClaims);
        }

        if (scopes.Contains("email", StringComparer.Ordinal))
        {
            allowed.AddRange(EmailClaims);
        }

        return bound.UserClaims.Where(claim => allowed.Contains(claim.Key)).ToDictionary(claim => claim.Key, claim => claim.Value);
    }
}
