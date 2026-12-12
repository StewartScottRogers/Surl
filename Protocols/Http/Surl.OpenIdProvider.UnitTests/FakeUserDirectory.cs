namespace Surl.OpenIdProvider;

/// <summary>
/// A directory with one user, <c>alice</c> with the password <c>pw</c>, and the claims a test checks an ID token against.
/// </summary>
internal sealed class FakeUserDirectory : IOAuth2UserDirectory
{
    public OAuth2User? Authenticate(string account, string password) =>
        account == "alice" && password == "pw"
            ? new OAuth2User("alice", new Dictionary<string, string>
            {
                ["name"] = "Alice Example",
                ["email"] = "alice@example.com",
                ["email_verified"] = "true",
                ["locale"] = "en-US",
            })
            : null;
}
