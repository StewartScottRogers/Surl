namespace Surl.Api;

/// <summary>
/// One user who may sign in at the authorization endpoint (<c>--oauth2-user account;claim=value...</c>, ADR-0211
/// decision 4), held in <see cref="SurlServerOptions.OAuth2Users"/>.
/// </summary>
/// <param name="Account">The name of an account; its password is the user's, and the ID token's <c>sub</c> is the name.</param>
/// <param name="Claims">
/// The claims the ID token carries besides <c>sub</c>: <c>name</c>, <c>given_name</c>, <c>family_name</c>,
/// <c>preferred_username</c>, <c>email</c>, <c>email_verified</c> (<c>true</c> or <c>false</c>) or <c>locale</c>. Null means none.
/// </param>
public sealed record SurlOAuth2User(string Account, IReadOnlyDictionary<string, string>? Claims = null);
