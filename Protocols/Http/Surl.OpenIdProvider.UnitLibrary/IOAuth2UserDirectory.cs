namespace Surl.OpenIdProvider;

/// <summary>
/// Judges the user an authorize request names with HTTP Basic (ADR-0211, decision 5). The HTTP server's composition implements it
/// over the account book, so the <c>--user</c> accounts, their rules and <c>refuse-login</c> apply; the provider never sees a password store.
/// </summary>
public interface IOAuth2UserDirectory
{
    /// <summary>
    /// Judges a login.
    /// </summary>
    /// <param name="account">The account name presented.</param>
    /// <param name="password">The password presented.</param>
    /// <returns>The user when the login is accepted and the account is one the provider serves; otherwise <see langword="null"/>.</returns>
    OAuth2User? Authenticate(string account, string password);
}
