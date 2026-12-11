namespace Surl.OpenIdProvider;

/// <summary>
/// What an ID token says (OpenID Connect Core 1.0 section 2), for <see cref="OAuth2JwtIssuer.IssueIdToken"/>.
/// </summary>
/// <param name="Issuer">The <c>iss</c> claim: the provider's issuer identifier.</param>
/// <param name="ClientId">The <c>aud</c> claim: the client the token is for.</param>
/// <param name="Subject">The <c>sub</c> claim: the user's identifier.</param>
/// <param name="AuthTime">The <c>auth_time</c> claim: when the user was authenticated.</param>
/// <param name="LifetimeSeconds">The lifetime in whole seconds, counted from the injected clock now.</param>
/// <param name="Nonce">The client's <c>nonce</c>, echoed unchanged; <see langword="null"/> when the request had none.</param>
/// <param name="AccessToken">The access token issued with it, whose hash becomes <c>at_hash</c>; <see langword="null"/> for none.</param>
/// <param name="UserClaims">
/// The user's other claims by name (section 5.1), such as <c>email</c>; <c>email_verified</c> is written as a JSON boolean when
/// its value is <c>true</c> or <c>false</c>. A name the token already fixes is ignored.
/// </param>
public sealed record OAuth2IdTokenRequest(
    string Issuer,
    string ClientId,
    string Subject,
    DateTimeOffset AuthTime,
    int LifetimeSeconds,
    string? Nonce,
    string? AccessToken,
    IReadOnlyDictionary<string, string> UserClaims);
