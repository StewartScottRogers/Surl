using System.Text;
using Surl.HttpServing;

namespace Surl.OpenIdProvider;

/// <summary>
/// What the provider claims, what it answers, and which Bearer tokens it honours (ADR-0211, decision 2).
/// </summary>
[TestClass]
public sealed class OpenIdProviderTests
{
    private static readonly DateTimeOffset Start = new(2026, 12, 11, 8, 0, 0, TimeSpan.Zero);

    [TestMethod]
    public void Claims_TheTokenPath_IsTrueAndNoOtherPathIs()
    {
        var (provider, _, _) = Make();

        Assert.IsTrue(provider.Claims("/oauth2/token"));
        Assert.IsFalse(provider.Claims("/oauth2/token/"));
        Assert.IsFalse(provider.Claims("/OAuth2/token"));
        Assert.IsFalse(provider.Claims("/file.txt"));
    }

    [TestMethod]
    public void Claims_AChosenTokenPath_ReplacesTheDefault()
    {
        var tokens = new OAuth2TokenBook(new ManualTimeProvider(Start), new FixedProviderRandom());
        var provider = new OpenIdProvider(new ClientCredentialsTokenEndpoint(new OAuth2ClientBook(), tokens, 60), tokens, "/t");

        Assert.IsTrue(provider.Claims("/t"));
        Assert.IsFalse(provider.Claims(OpenIdProvider.DefaultTokenPath));
    }

    [TestMethod]
    public async Task AnswerAsync_ATokenRequest_IsAnsweredByTheTokenEndpoint()
    {
        var (provider, _, _) = Make();
        var fields = new List<KeyValuePair<string, string>> { new("Content-Type", "application/x-www-form-urlencoded") };
        var request = new HttpRequest("POST", "/oauth2/token", null, fields, new FakeRequestBody("grant_type=client_credentials&client_id=app&client_secret=s3cret"));

        var answer = await provider.AnswerAsync(request, CancellationToken.None);

        Assert.AreEqual(200, answer.Status.Code);
        StringAssert.Contains(Encoding.UTF8.GetString(((HttpAnswerBody.Bytes)answer.Body).Content.Span), "\"access_token\"");
    }

    [TestMethod]
    public void TryAcceptToken_ALiveToken_NamesItsPrincipal()
    {
        var (provider, tokens, _) = Make();
        tokens.Seed("tok", "app", "alice", "read", 60);

        var accepted = provider.TryAcceptToken("tok"u8, out var principal);

        Assert.IsTrue(accepted);
        Assert.AreEqual(new OAuth2Principal("alice", "app", "read"), principal);
        Assert.IsFalse(provider.IsExpiredOrRevoked("tok"u8));
    }

    [TestMethod]
    public void TryAcceptToken_AnUnknownToken_IsNotAcceptedAndNotExpired()
    {
        var (provider, _, _) = Make();

        var accepted = provider.TryAcceptToken("nothing"u8, out var principal);

        Assert.IsFalse(accepted);
        Assert.IsNull(principal);
        Assert.IsFalse(provider.IsExpiredOrRevoked("nothing"u8));
    }

    [TestMethod]
    public void TryAcceptToken_AnExpiredToken_IsNotAcceptedAndIsExpired()
    {
        var (provider, tokens, clock) = Make();
        tokens.Seed("tok", "app", "app", null, 60);
        clock.Advance(TimeSpan.FromSeconds(60));

        Assert.IsFalse(provider.TryAcceptToken("tok"u8, out var principal));
        Assert.IsNull(principal);
        Assert.IsTrue(provider.IsExpiredOrRevoked("tok"u8));
    }

    [TestMethod]
    public void IsExpired_ExpiredLiveRevokedAndUnknownTokens_IsTrueOnlyForTheExpiredOne()
    {
        var (provider, tokens, clock) = Make();
        tokens.Seed("old", "app", "app", null, 60);
        tokens.Seed("fresh", "app", "app", null, 600);
        var revoked = tokens.Seed("gone", "app", "app", null, 600);
        tokens.Revoke(revoked.Id);
        clock.Advance(TimeSpan.FromSeconds(60));

        Assert.IsTrue(provider.IsExpired("old"u8));
        Assert.IsFalse(provider.IsExpired("fresh"u8));
        Assert.IsFalse(provider.IsExpired("gone"u8));
        Assert.IsFalse(provider.IsExpired("nothing"u8));
    }

    [TestMethod]
    public void TryAcceptToken_ARevokedToken_IsNotAcceptedAndIsRevoked()
    {
        var (provider, tokens, _) = Make();
        var token = tokens.Seed("tok", "app", "app", null, 60);
        tokens.Revoke(token.Id);

        Assert.IsFalse(provider.TryAcceptToken("tok"u8, out _));
        Assert.IsTrue(provider.IsExpiredOrRevoked("tok"u8));
    }

    private static (OpenIdProvider Provider, OAuth2TokenBook Tokens, ManualTimeProvider Clock) Make()
    {
        var clock = new ManualTimeProvider(Start);
        var clients = new OAuth2ClientBook();
        clients.Add("app", "s3cret");
        var tokens = new OAuth2TokenBook(clock, new FixedProviderRandom());

        return (new OpenIdProvider(new ClientCredentialsTokenEndpoint(clients, tokens, 3600), tokens), tokens, clock);
    }
}
