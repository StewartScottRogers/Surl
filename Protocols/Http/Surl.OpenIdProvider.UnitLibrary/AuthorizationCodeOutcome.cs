namespace Surl.OpenIdProvider;

/// <summary>
/// What an authorization code exchange came to.
/// </summary>
/// <param name="Error">Why the exchange was refused, or <see langword="null"/> when it was not.</param>
/// <param name="NeedsIssuer">Whether the exchange could not start because no issuer is known yet.</param>
/// <param name="Token">The access token issued.</param>
/// <param name="IdToken">The ID token issued with it, when the scope held <c>openid</c>.</param>
/// <param name="RefreshToken">The refresh token's value, when the endpoint serves refresh tokens and the grant gives one.</param>
internal sealed record AuthorizationCodeOutcome(OAuth2Error? Error, bool NeedsIssuer, OAuth2IssuedToken? Token, string? IdToken, string? RefreshToken = null)
{
    /// <summary>
    /// The outcome when no issuer is known, so no code is spent.
    /// </summary>
    public static AuthorizationCodeOutcome NoIssuer { get; } = new(null, true, null, null);

    /// <summary>
    /// An outcome that refuses with an error.
    /// </summary>
    /// <param name="error">The error.</param>
    /// <returns>The outcome.</returns>
    public static AuthorizationCodeOutcome Refused(OAuth2Error error) => new(error, false, null, null);
}
