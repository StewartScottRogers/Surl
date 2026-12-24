namespace Surl.OpenIdProvider;

/// <summary>
/// The token endpoint's device code grant (RFC 8628 sections 3.4 and 3.5; ADR-0211, decision 5). The client is already
/// authenticated; this polls the device code and answers with the section 3.5 error the poll found, or, once a test has approved
/// the user code, issues the access token and, for the scope <c>openid</c> when an ID token signer is known, an ID token. Nothing
/// it returns for a refusal names the device code.
/// </summary>
/// <param name="devices">The device codes issued by the device authorization endpoint.</param>
/// <param name="tokens">The book access tokens are issued into.</param>
/// <param name="accessTokenIssuer">Signs JWT access tokens; <see langword="null"/> for opaque ones.</param>
/// <param name="idTokenIssuer">Signs ID tokens; <see langword="null"/> when none is issued.</param>
/// <param name="tokenLifetimeSeconds">The access token's lifetime, which the ID token shares.</param>
/// <param name="refreshTokens">When given, each approved poll also issues a refresh token into this book.</param>
internal sealed class DeviceCodeTokenGrant(
    OAuth2DeviceCodeBook devices,
    OAuth2TokenBook tokens,
    OAuth2JwtIssuer? accessTokenIssuer,
    OAuth2JwtIssuer? idTokenIssuer,
    int tokenLifetimeSeconds,
    OAuth2RefreshTokenBook? refreshTokens = null)
{
    /// <summary>
    /// Polls a device code.
    /// </summary>
    /// <param name="clientId">The authenticated client.</param>
    /// <param name="form">The token request's parameters.</param>
    /// <param name="issuer">The issuer, or <see langword="null"/> when none is known.</param>
    /// <param name="keys">The keys the access token and the refresh token are bound to by the request's DPoP proof (RFC 9449 section 5).</param>
    /// <param name="exchangeId">The exchange of the token request, which each book change names; <see langword="null"/> when none is given.</param>
    /// <returns>The tokens, or why not.</returns>
    public AuthorizationCodeOutcome Exchange(string clientId, Dictionary<string, string> form, string? issuer, DpopTokenKeys keys, long? exchangeId)
    {
        if (!form.TryGetValue("device_code", out var deviceCode))
        {
            return AuthorizationCodeOutcome.Refused(OAuth2Error.InvalidRequest);
        }

        if (issuer is null && (accessTokenIssuer ?? idTokenIssuer) is not null)
        {
            return AuthorizationCodeOutcome.NoIssuer;
        }

        var poll = devices.Poll(deviceCode, clientId, exchangeId);

        return poll.Outcome switch
        {
            OAuth2DevicePollOutcome.Approved => Issue(clientId, issuer, poll, keys, exchangeId),
            OAuth2DevicePollOutcome.Pending => AuthorizationCodeOutcome.Refused(OAuth2Error.AuthorizationPending),
            OAuth2DevicePollOutcome.SlowDown => AuthorizationCodeOutcome.Refused(OAuth2Error.SlowDown),
            OAuth2DevicePollOutcome.Denied => AuthorizationCodeOutcome.Refused(OAuth2Error.AccessDenied),
            OAuth2DevicePollOutcome.Expired => AuthorizationCodeOutcome.Refused(OAuth2Error.ExpiredToken),
            _ => AuthorizationCodeOutcome.Refused(OAuth2Error.InvalidGrant),
        };
    }

    private AuthorizationCodeOutcome Issue(string clientId, string? issuer, OAuth2DevicePoll approved, DpopTokenKeys keys, long? exchangeId)
    {
        var subject = approved.Subject!;
        var token = accessTokenIssuer is null
            ? tokens.Issue(clientId, subject, approved.Scope, tokenLifetimeSeconds, keys.Access, exchangeId)
            : tokens.Seed(
                accessTokenIssuer.IssueAccessToken(issuer!, clientId, subject, approved.Scope, tokenLifetimeSeconds, keys.Access),
                clientId, subject, approved.Scope, tokenLifetimeSeconds, keys.Access, exchangeId);

        var idToken = idTokenIssuer is not null && OAuth2Scope.IncludesOpenId(approved.Scope)
            ? idTokenIssuer.IssueIdToken(new OAuth2IdTokenRequest(
                issuer!, clientId, subject, approved.ApprovedAt!.Value, tokenLifetimeSeconds, null, token.Value, new Dictionary<string, string>()))
            : null;

        return new AuthorizationCodeOutcome(null, false, token, idToken, refreshTokens?.Issue(clientId, subject, approved.Scope, keys.Refresh, exchangeId).Value);
    }
}
