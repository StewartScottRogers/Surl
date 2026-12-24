namespace Surl.OpenIdProvider;

/// <summary>
/// The token endpoint's refresh token grant (RFC 6749 section 6; ADR-0211, the refresh and expiry decision). The client is already
/// authenticated; this spends the refresh token, issues a new access token for the scope it was granted or a narrower one asked for,
/// and rotates: the answer carries a new refresh token. Nothing it returns for a refusal names the refresh token.
/// </summary>
/// <param name="refreshTokens">The refresh tokens the code and device grants issued.</param>
/// <param name="tokens">The book access tokens are issued into.</param>
/// <param name="accessTokenIssuer">Signs JWT access tokens; <see langword="null"/> for opaque ones.</param>
/// <param name="tokenLifetimeSeconds">The access token's lifetime.</param>
internal sealed class RefreshTokenGrant(
    OAuth2RefreshTokenBook refreshTokens,
    OAuth2TokenBook tokens,
    OAuth2JwtIssuer? accessTokenIssuer,
    int tokenLifetimeSeconds)
{
    /// <summary>
    /// Exchanges a refresh token for a new access token and a new refresh token.
    /// </summary>
    /// <param name="clientId">The authenticated client.</param>
    /// <param name="form">The token request's parameters.</param>
    /// <param name="issuer">The issuer, or <see langword="null"/> when none is known.</param>
    /// <param name="keys">The keys the access token and the refresh token are bound to by the request's DPoP proof (RFC 9449 section 5).</param>
    /// <param name="exchangeId">The exchange of the token request, which each book change names; <see langword="null"/> when none is given.</param>
    /// <returns>The tokens, or why not.</returns>
    public AuthorizationCodeOutcome Exchange(string clientId, Dictionary<string, string> form, string? issuer, DpopTokenKeys keys, long? exchangeId)
    {
        var scope = form.GetValueOrDefault("scope");
        if (!form.TryGetValue("refresh_token", out var refreshToken))
        {
            return AuthorizationCodeOutcome.Refused(OAuth2Error.InvalidRequest);
        }

        if (scope is not null && !OAuth2Scope.IsValid(scope))
        {
            return AuthorizationCodeOutcome.Refused(OAuth2Error.InvalidScope);
        }

        if (issuer is null && accessTokenIssuer is not null)
        {
            return AuthorizationCodeOutcome.NoIssuer;
        }

        var redemption = refreshTokens.Redeem(refreshToken, clientId, scope, keys.Access, exchangeId);

        return redemption.Outcome switch
        {
            OAuth2RefreshOutcome.Redeemed => Issue(clientId, issuer, redemption, scope ?? redemption.Scope, keys, exchangeId),
            OAuth2RefreshOutcome.ScopeExceeded => AuthorizationCodeOutcome.Refused(OAuth2Error.InvalidScope),
            _ => AuthorizationCodeOutcome.Refused(OAuth2Error.InvalidGrant),
        };
    }

    private AuthorizationCodeOutcome Issue(string clientId, string? issuer, OAuth2RefreshRedemption redeemed, string? accessScope, DpopTokenKeys keys, long? exchangeId)
    {
        var subject = redeemed.Subject!;
        var token = accessTokenIssuer is null
            ? tokens.Issue(clientId, subject, accessScope, tokenLifetimeSeconds, keys.Access, exchangeId)
            : tokens.Seed(
                accessTokenIssuer.IssueAccessToken(issuer!, clientId, subject, accessScope, tokenLifetimeSeconds, keys.Access),
                clientId, subject, accessScope, tokenLifetimeSeconds, keys.Access, exchangeId);

        return new AuthorizationCodeOutcome(null, false, token, null, refreshTokens.Issue(clientId, subject, redeemed.Scope, keys.Refresh, exchangeId).Value);
    }
}
