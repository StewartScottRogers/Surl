namespace Surl.OpenIdProvider;

/// <summary>
/// The result of presenting a refresh token.
/// </summary>
/// <param name="Outcome">Whether the refresh token was spent, and if not why.</param>
/// <param name="Subject">Who the refresh token stands for when <paramref name="Outcome"/> is <see cref="OAuth2RefreshOutcome.Redeemed"/>.</param>
/// <param name="Scope">The scope the refresh token was granted, or <see langword="null"/>; set only when redeemed.</param>
public sealed record OAuth2RefreshRedemption(OAuth2RefreshOutcome Outcome, string? Subject, string? Scope)
{
    /// <summary>
    /// Gets the redemption of a refresh token that is not live for the client.
    /// </summary>
    public static OAuth2RefreshRedemption Invalid { get; } = new(OAuth2RefreshOutcome.Invalid, null, null);

    /// <summary>
    /// Gets the redemption of a refresh token asked to give more scope than it was granted.
    /// </summary>
    public static OAuth2RefreshRedemption ScopeExceeded { get; } = new(OAuth2RefreshOutcome.ScopeExceeded, null, null);
}
