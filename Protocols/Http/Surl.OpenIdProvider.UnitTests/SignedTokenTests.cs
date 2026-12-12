using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Surl.HttpServing;
using Surl.Jose;

namespace Surl.OpenIdProvider;

/// <summary>
/// JWT access tokens (RFC 9068 section 2.2) and ID tokens (OpenID Connect Core 1.0 section 2) signed with the JWKS key, and the
/// Bearer check that honours the first. Claims are compared, never whole tokens: ES256 signatures differ from run to run.
/// </summary>
[TestClass]
public sealed class SignedTokenTests
{
    private const string Issuer = "https://127.0.0.1:8443";
    private static readonly DateTimeOffset Start = new(2026, 12, 11, 8, 0, 0, TimeSpan.Zero);

    [TestMethod]
    public void IssueAccessToken_VerifiesWithThePublishedKey_AndHasEveryRfc9068Claim()
    {
        var issuer = Make(out _);

        var token = issuer.IssueAccessToken(Issuer, "app", "app", "read write", 3600);

        var verification = Jws.Verify(token, issuer.PublicKey);
        Assert.IsTrue(verification.IsValid);
        Assert.AreEqual("at+jwt", verification.Header!.Type);
        Assert.AreEqual("ES256", verification.Header.Algorithm);
        Assert.AreEqual(issuer.PublicKey.Thumbprint(), verification.Header.KeyId);
        var claims = Claims(verification.Payload);
        Assert.AreEqual(Issuer, claims.GetProperty("iss").GetString());
        Assert.AreEqual(Issuer, claims.GetProperty("aud").GetString());
        Assert.AreEqual("app", claims.GetProperty("sub").GetString());
        Assert.AreEqual("app", claims.GetProperty("client_id").GetString());
        Assert.AreEqual(Start.ToUnixTimeSeconds(), claims.GetProperty("iat").GetInt64());
        Assert.AreEqual(Start.ToUnixTimeSeconds() + 3600, claims.GetProperty("exp").GetInt64());
        Assert.AreEqual(Base64Url.Encode(Enumerable.Range(0, 16).Select(index => (byte)index).ToArray()), claims.GetProperty("jti").GetString());
        Assert.AreEqual("read write", claims.GetProperty("scope").GetString());
    }

    [TestMethod]
    public void IssueAccessToken_WithoutAScope_HasNoScopeClaim()
    {
        var issuer = Make(out _);

        var claims = Claims(Jws.Verify(issuer.IssueAccessToken(Issuer, "app", "app", null, 60), issuer.PublicKey).Payload);

        Assert.IsFalse(claims.TryGetProperty("scope", out _));
    }

    [TestMethod]
    public void IssueAccessToken_TheSameSeedAndClock_GiveTheSameKeyAndTheSameClaims()
    {
        var first = new OAuth2JwtIssuer(new ManualTimeProvider(Start), new SeededProviderRandom(7));
        var second = new OAuth2JwtIssuer(new ManualTimeProvider(Start), new SeededProviderRandom(7));

        var firstToken = first.IssueAccessToken(Issuer, "app", "app", null, 60);
        var secondToken = second.IssueAccessToken(Issuer, "app", "app", null, 60);

        Assert.AreEqual(first.PublicKey.Thumbprint(), second.PublicKey.Thumbprint());
        Assert.AreEqual(firstToken.Split('.')[1], secondToken.Split('.')[1]);
        Assert.IsTrue(Jws.Verify(firstToken, second.PublicKey).IsValid);
    }

    [TestMethod]
    public void IssueIdToken_HasEveryRequiredClaim_EchoesTheNonce_AndHashesTheAccessToken()
    {
        var issuer = Make(out _);
        var request = new OAuth2IdTokenRequest(
            Issuer, "app", "alice", Start.AddSeconds(-30), 600, "n-0S6_WzA2Mj", "the-access-token", new Dictionary<string, string>());

        var token = issuer.IssueIdToken(request);

        var verification = Jws.Verify(token, issuer.PublicKey);
        Assert.IsTrue(verification.IsValid);
        Assert.AreEqual("JWT", verification.Header!.Type);
        var claims = Claims(verification.Payload);
        Assert.AreEqual(Issuer, claims.GetProperty("iss").GetString());
        Assert.AreEqual("alice", claims.GetProperty("sub").GetString());
        Assert.AreEqual("app", claims.GetProperty("aud").GetString());
        Assert.AreEqual(Start.ToUnixTimeSeconds() + 600, claims.GetProperty("exp").GetInt64());
        Assert.AreEqual(Start.ToUnixTimeSeconds(), claims.GetProperty("iat").GetInt64());
        Assert.AreEqual(Start.ToUnixTimeSeconds() - 30, claims.GetProperty("auth_time").GetInt64());
        Assert.AreEqual("n-0S6_WzA2Mj", claims.GetProperty("nonce").GetString());
        var digest = SHA256.HashData(Encoding.ASCII.GetBytes("the-access-token"));
        Assert.AreEqual(Base64Url.Encode(digest.AsSpan(0, 16)), claims.GetProperty("at_hash").GetString());
    }

    [TestMethod]
    public void IssueIdToken_WithoutANonceOrAnAccessToken_HasNeitherClaim()
    {
        var issuer = Make(out _);
        var request = new OAuth2IdTokenRequest(Issuer, "app", "alice", Start, 60, null, null, new Dictionary<string, string>());

        var claims = Claims(Jws.Verify(issuer.IssueIdToken(request), issuer.PublicKey).Payload);

        Assert.IsFalse(claims.TryGetProperty("nonce", out _));
        Assert.IsFalse(claims.TryGetProperty("at_hash", out _));
    }

    [TestMethod]
    public void IssueIdToken_UserClaims_AreWritten_WithEmailVerifiedABooleanAndFixedClaimsKept()
    {
        var issuer = Make(out _);
        var userClaims = new Dictionary<string, string>
        {
            ["email"] = "alice@example.test",
            ["email_verified"] = "true",
            ["sub"] = "mallory",
            ["name"] = "Alice",
        };
        var request = new OAuth2IdTokenRequest(Issuer, "app", "alice", Start, 60, null, null, userClaims);

        var claims = Claims(Jws.Verify(issuer.IssueIdToken(request), issuer.PublicKey).Payload);

        Assert.AreEqual("alice", claims.GetProperty("sub").GetString());
        Assert.AreEqual("alice@example.test", claims.GetProperty("email").GetString());
        Assert.AreEqual("Alice", claims.GetProperty("name").GetString());
        Assert.AreEqual(JsonValueKind.True, claims.GetProperty("email_verified").ValueKind);
    }

    [TestMethod]
    public void IssueIdToken_EmailVerifiedThatIsNotABoolean_IsWrittenAsText()
    {
        var issuer = Make(out _);
        var userClaims = new Dictionary<string, string> { ["email_verified"] = "maybe" };
        var request = new OAuth2IdTokenRequest(Issuer, "app", "alice", Start, 60, null, null, userClaims);

        var claims = Claims(Jws.Verify(issuer.IssueIdToken(request), issuer.PublicKey).Payload);

        Assert.AreEqual("maybe", claims.GetProperty("email_verified").GetString());
    }

    [TestMethod]
    public void IsLiveAccessToken_ATokenItIssued_IsLiveUntilItsExpPasses()
    {
        var issuer = Make(out var clock);
        var token = issuer.IssueAccessToken(Issuer, "app", "app", null, 60);

        clock.Advance(TimeSpan.FromSeconds(59));
        var before = issuer.IsLiveAccessToken(token);
        clock.Advance(TimeSpan.FromSeconds(1));

        Assert.IsTrue(before);
        Assert.IsFalse(issuer.IsLiveAccessToken(token));
    }

    [TestMethod]
    public void IsLiveAccessToken_ATokenAnotherKeySigned_IsRefused()
    {
        var issuer = Make(out _);
        var other = new OAuth2JwtIssuer(new ManualTimeProvider(Start), new SeededProviderRandom(99));

        Assert.IsFalse(issuer.IsLiveAccessToken(other.IssueAccessToken(Issuer, "app", "app", null, 60)));
    }

    [TestMethod]
    public void IsLiveAccessToken_AnIdTokenItSigned_AndTextThatIsNoJwt_AreRefused()
    {
        var issuer = Make(out _);
        var idToken = issuer.IssueIdToken(new OAuth2IdTokenRequest(Issuer, "app", "alice", Start, 60, null, null, new Dictionary<string, string>()));

        Assert.IsFalse(issuer.IsLiveAccessToken(idToken));
        Assert.IsFalse(issuer.IsLiveAccessToken("not-a-jwt"));
    }

    [TestMethod]
    public async Task TokenEndpoint_WithAJwtIssuer_AnswersASignedTokenTheBookHolds()
    {
        var issuer = Make(out var clock);
        var tokens = new OAuth2TokenBook(clock, new FixedProviderRandom());
        var endpoint = new ClientCredentialsTokenEndpoint(NewClients(), tokens, 120, issuer);

        var answer = await endpoint.AnswerAsync(TokenRequest("scope=read"), CancellationToken.None, Issuer);

        Assert.AreEqual(200, answer.Status.Code);
        var body = Claims(((HttpAnswerBody.Bytes)answer.Body).Content.ToArray());
        var token = body.GetProperty("access_token").GetString()!;
        Assert.AreEqual("Bearer", body.GetProperty("token_type").GetString());
        Assert.AreEqual(120, body.GetProperty("expires_in").GetInt32());
        Assert.IsTrue(Jws.Verify(token, issuer.PublicKey).IsValid);
        Assert.AreEqual(OAuth2TokenState.Live, tokens.Check(token));
        Assert.AreEqual(new OAuth2Principal("app", "app", "read"), tokens.Lookup(token).Principal);
    }

    [TestMethod]
    public async Task TokenEndpoint_WithAJwtIssuerAndNoIssuerKnown_Answers503()
    {
        var issuer = Make(out var clock);
        var endpoint = new ClientCredentialsTokenEndpoint(NewClients(), new OAuth2TokenBook(clock, new FixedProviderRandom()), 120, issuer);

        var answer = await endpoint.AnswerAsync(TokenRequest(null), CancellationToken.None);

        Assert.AreEqual(503, answer.Status.Code);
    }

    [TestMethod]
    public async Task Provider_AcceptsAJwtItIssued_AndTheJwksKeyVerifiesIt()
    {
        var issuer = Make(out var clock);
        var (provider, _) = MakeProvider(issuer, clock);

        var issued = await provider.AnswerAsync(TokenRequest(null), CancellationToken.None, Issuer);
        var token = Claims(((HttpAnswerBody.Bytes)issued.Body).Content.ToArray()).GetProperty("access_token").GetString()!;
        var jwks = await provider.AnswerAsync(Get("/oauth2/jwks"), CancellationToken.None, Issuer);
        var published = Claims(((HttpAnswerBody.Bytes)jwks.Body).Content.ToArray()).GetProperty("keys")[0].GetRawText();

        Assert.IsTrue(JsonWebKey.TryParse(published, out var key));
        Assert.IsTrue(Jws.Verify(token, key!).IsValid);
        Assert.IsTrue(provider.TryAcceptToken(Encoding.Latin1.GetBytes(token), out var principal));
        Assert.AreEqual("app", principal!.Name);
    }

    [TestMethod]
    public void Provider_AJwtAnotherKeySigned_IsRefusedEvenWhenTheBookHoldsIt()
    {
        var issuer = Make(out var clock);
        var (provider, tokens) = MakeProvider(issuer, clock);
        var forged = new OAuth2JwtIssuer(clock, new SeededProviderRandom(99)).IssueAccessToken(Issuer, "app", "app", null, 3600);
        tokens.Seed(forged, "app", "app", null, 3600);

        Assert.IsFalse(provider.TryAcceptToken(Encoding.Latin1.GetBytes(forged), out var principal));
        Assert.IsNull(principal);
    }

    [TestMethod]
    public void Provider_AJwtWhoseExpHasPassed_IsRefusedOnTheInjectedClock()
    {
        var issuer = Make(out var clock);
        var (provider, tokens) = MakeProvider(issuer, clock);
        var token = issuer.IssueAccessToken(Issuer, "app", "app", null, 60);
        tokens.Seed(token, "app", "app", null, 3600);
        clock.Advance(TimeSpan.FromSeconds(60));

        Assert.IsFalse(provider.TryAcceptToken(Encoding.Latin1.GetBytes(token), out _));
    }

    [TestMethod]
    public void Provider_AnOpaqueTokenAndAJwtTheBookNeverHeld_BehaveAsBefore()
    {
        var issuer = Make(out var clock);
        var (provider, tokens) = MakeProvider(issuer, clock);
        tokens.Seed("opaque", "app", "app", null, 60);
        var unseen = issuer.IssueAccessToken(Issuer, "app", "app", null, 60);

        Assert.IsTrue(provider.TryAcceptToken("opaque"u8, out _));
        Assert.IsFalse(provider.TryAcceptToken(Encoding.Latin1.GetBytes(unseen), out _));
    }

    [TestMethod]
    public void Provider_WithoutAJwtIssuer_TreatsADottedBookTokenAsOpaque()
    {
        var clock = new ManualTimeProvider(Start);
        var tokens = new OAuth2TokenBook(clock, new FixedProviderRandom());
        var provider = new OpenIdProvider(new ClientCredentialsTokenEndpoint(NewClients(), tokens, 60), tokens);
        tokens.Seed("a.b.c", "app", "app", null, 60);

        Assert.IsTrue(provider.TryAcceptToken("a.b.c"u8, out _));
    }

    private static OAuth2JwtIssuer Make(out ManualTimeProvider clock)
    {
        clock = new ManualTimeProvider(Start);

        return new OAuth2JwtIssuer(clock, new FixedProviderRandom());
    }

    private static (OpenIdProvider Provider, OAuth2TokenBook Tokens) MakeProvider(OAuth2JwtIssuer issuer, ManualTimeProvider clock)
    {
        var tokens = new OAuth2TokenBook(clock, new FixedProviderRandom());
        var endpoint = new ClientCredentialsTokenEndpoint(NewClients(), tokens, 3600, issuer);

        return (new OpenIdProvider(endpoint, tokens, jwtIssuer: issuer), tokens);
    }

    private static OAuth2ClientBook NewClients()
    {
        var clients = new OAuth2ClientBook();
        clients.Add("app", "s3cret");

        return clients;
    }

    private static HttpRequest TokenRequest(string? extra)
    {
        var fields = new List<KeyValuePair<string, string>> { new("Content-Type", "application/x-www-form-urlencoded") };
        var body = "grant_type=client_credentials&client_id=app&client_secret=s3cret" + (extra is null ? string.Empty : "&" + extra);

        return new HttpRequest("POST", "/oauth2/token", null, fields, new FakeRequestBody(body));
    }

    private static HttpRequest Get(string path) =>
        new("GET", path, null, [], new FakeRequestBody(string.Empty));

    private static JsonElement Claims(byte[] json)
    {
        using var document = JsonDocument.Parse(json);

        return document.RootElement.Clone();
    }
}
