namespace Surl.OpenIdProvider;

/// <summary>
/// What presenting a refresh token to the refresh token book came to (RFC 6749 section 6).
/// </summary>
public enum OAuth2RefreshOutcome
{
    /// <summary>
    /// The refresh token was live and is now spent.
    /// </summary>
    Redeemed,

    /// <summary>
    /// The book holds no live refresh token of that value for that client: it is unknown, expired, spent, revoked or another client's.
    /// </summary>
    Invalid,

    /// <summary>
    /// The scope asked for goes beyond the scope the refresh token was granted (section 6), so the refresh token is not spent.
    /// </summary>
    ScopeExceeded,
}
