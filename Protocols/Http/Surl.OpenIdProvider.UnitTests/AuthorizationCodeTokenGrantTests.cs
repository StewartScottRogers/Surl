using System.Text.Json;
using Surl.Jose;

namespace Surl.OpenIdProvider;

/// <summary>
/// RFC 6749 section 4.1.3 and 4.1.4, RFC 7636 section 4.5 and 4.6 (with Appendix B's verifier), and OpenID Connect Core section 3.1.3,
/// through the token endpoint the HTTP server hosts.
/// </summary>
[TestClass]
public sealed class AuthorizationCodeTokenGrantTests
{
    private const string Token = FixedProviderRandom.FirstThirtyTwoBytesBase64Url;

    [TestMethod]
    public async Task Exchange_Rfc7636AppendixBVerifier_AnswersTheSection44TokenResponse()
    {
        var harness = new CodeFlowHarness();
        var code = await harness.CodeAsync(extra: "scope=read");

        var body = CodeFlowHarness.ExchangeBody(code).Replace("&client_id=pub", string.Empty, StringComparison.Ordinal);

        var answer = await harness.ExchangeAsync(body, CodeFlowHarness.BasicApp);

        Assert.AreEqual(200, answer.Status.Code);
        Assert.AreEqual($$"""{"access_token":"{{Token}}","token_type":"Bearer","expires_in":3600,"scope":"read"}""", CodeFlowHarness.BodyText(answer));
        Assert.AreEqual("no-store", CodeFlowHarness.Field(answer, "Cache-Control"));
        Assert.AreEqual(OAuth2TokenState.Live, harness.Tokens.Check(Token));
        Assert.AreEqual("alice", harness.Tokens.Lookup(Token).Principal!.Name);
        Assert.AreEqual(OAuth2CodeState.Used, harness.Codes.List()[0].State);
    }

    [TestMethod]
    public async Task Exchange_PublicClientWithClientIdAlone_Succeeds()
    {
        var harness = new CodeFlowHarness();
        var code = await harness.CodeAsync("pub");

        var answer = await harness.ExchangeAsync(CodeFlowHarness.ExchangeBody(code));

        Assert.AreEqual(200, answer.Status.Code);
        Assert.AreEqual($$"""{"access_token":"{{Token}}","token_type":"Bearer","expires_in":3600}""", CodeFlowHarness.BodyText(answer));
    }

    [TestMethod]
    public async Task Exchange_WrongVerifier_IsInvalidGrantAndBurnsTheCode()
    {
        var harness = new CodeFlowHarness();
        var code = await harness.CodeAsync("pub");
        var wrong = new string('a', 43);

        var first = await harness.ExchangeAsync(CodeFlowHarness.ExchangeBody(code, wrong));
        var second = await harness.ExchangeAsync(CodeFlowHarness.ExchangeBody(code));

        AssertInvalidGrant(first, code, wrong);
        AssertInvalidGrant(second, code, wrong);
        Assert.AreEqual(OAuth2TokenState.Unknown, harness.Tokens.Check(Token));
    }

    [TestMethod]
    [DataRow("short")]
    [DataRow("dBjftJeZ4CVP-mJ92K9JRDjeKV3G1Ldp3hRwXYXBQ3w+")]
    public async Task Exchange_MalformedVerifier_IsInvalidGrant(string verifier)
    {
        var harness = new CodeFlowHarness();
        var code = await harness.CodeAsync("pub");

        var answer = await harness.ExchangeAsync(CodeFlowHarness.ExchangeBody(code, verifier));

        AssertInvalidGrant(answer, code, verifier);
    }

    [TestMethod]
    public async Task Exchange_ReusedCode_IsInvalidGrantAndRevokesTheTokenItMade()
    {
        var harness = new CodeFlowHarness();
        var code = await harness.CodeAsync("pub");
        await harness.ExchangeAsync(CodeFlowHarness.ExchangeBody(code));

        var answer = await harness.ExchangeAsync(CodeFlowHarness.ExchangeBody(code));

        AssertInvalidGrant(answer, code, PkceTests.AppendixBVerifier);
        Assert.AreEqual(OAuth2TokenState.Revoked, harness.Tokens.Check(Token));
    }

    [TestMethod]
    public async Task Exchange_ExpiredCode_IsInvalidGrant_AndOneSecondEarlierIsNot()
    {
        var harness = new CodeFlowHarness();
        var early = await harness.CodeAsync("pub");
        harness.Clock.Advance(TimeSpan.FromSeconds(59));
        var okAnswer = await harness.ExchangeAsync(CodeFlowHarness.ExchangeBody(early));
        var late = await harness.AuthorizeAsync(CodeFlowHarness.Query("pub"));
        harness.Clock.Advance(TimeSpan.FromSeconds(60));

        var answer = await harness.ExchangeAsync(CodeFlowHarness.ExchangeBody(CodeFlowHarness.Parameters(late)["code"]));

        Assert.AreEqual(200, okAnswer.Status.Code);
        AssertInvalidGrant(answer, Token, PkceTests.AppendixBVerifier);
    }

    [TestMethod]
    public async Task Exchange_AnotherClientsCode_IsInvalidGrant()
    {
        var harness = new CodeFlowHarness();
        var code = await harness.CodeAsync("app");

        var answer = await harness.ExchangeAsync(CodeFlowHarness.ExchangeBody(code, clientId: "pub"));

        AssertInvalidGrant(answer, code, PkceTests.AppendixBVerifier);
    }

    [TestMethod]
    public async Task Exchange_AnotherRedirectUri_IsInvalidGrant()
    {
        var harness = new CodeFlowHarness();
        var code = await harness.CodeAsync("pub");

        var answer = await harness.ExchangeAsync(CodeFlowHarness.ExchangeBody(code, redirectUri: "https://app.example/other"));

        AssertInvalidGrant(answer, code, PkceTests.AppendixBVerifier);
    }

    [TestMethod]
    public async Task Exchange_UnknownCode_IsInvalidGrant()
    {
        var harness = new CodeFlowHarness();

        var answer = await harness.ExchangeAsync(CodeFlowHarness.ExchangeBody("nope"));

        AssertInvalidGrant(answer, "nope", PkceTests.AppendixBVerifier);
    }

    [TestMethod]
    [DataRow("grant_type=authorization_code&redirect_uri=https%3A%2F%2Fapp.example%2Fcb&code_verifier=v&client_id=pub")]
    [DataRow("grant_type=authorization_code&code=c&code_verifier=v&client_id=pub")]
    [DataRow("grant_type=authorization_code&code=c&redirect_uri=https%3A%2F%2Fapp.example%2Fcb&client_id=pub")]
    public async Task Exchange_MissingCodeRedirectUriOrVerifier_IsInvalidRequest(string body)
    {
        var harness = new CodeFlowHarness();

        var answer = await harness.ExchangeAsync(body);

        Assert.AreEqual(400, answer.Status.Code);
        Assert.Contains("\"error\":\"invalid_request\"", CodeFlowHarness.BodyText(answer));
    }

    [TestMethod]
    public async Task Exchange_PublicClientSendingASecret_IsInvalidClient()
    {
        var harness = new CodeFlowHarness();
        var code = await harness.CodeAsync("pub");

        var answer = await harness.ExchangeAsync(CodeFlowHarness.ExchangeBody(code) + "&client_secret=guess");

        Assert.AreEqual(400, answer.Status.Code);
        Assert.Contains("\"error\":\"invalid_client\"", CodeFlowHarness.BodyText(answer));
    }

    [TestMethod]
    public async Task Exchange_ConfidentialClientWithNoSecret_IsInvalidClient()
    {
        var harness = new CodeFlowHarness();
        var code = await harness.CodeAsync("app");

        var answer = await harness.ExchangeAsync(CodeFlowHarness.ExchangeBody(code, clientId: "app"));

        Assert.Contains("\"error\":\"invalid_client\"", CodeFlowHarness.BodyText(answer));
        Assert.AreEqual(OAuth2CodeState.Pending, harness.Codes.List()[0].State);
    }

    [TestMethod]
    public async Task Exchange_BasicCredentialsThatAreNotWellFormed_AreInvalidClientWithAChallenge()
    {
        var harness = new CodeFlowHarness();
        var code = await harness.CodeAsync("pub");

        var answer = await harness.ExchangeAsync(CodeFlowHarness.ExchangeBody(code).Replace("&client_id=pub", string.Empty, StringComparison.Ordinal), "Basic !!!");

        Assert.AreEqual(401, answer.Status.Code);
        Assert.AreEqual("Basic realm=\"oauth2\"", CodeFlowHarness.Field(answer, "WWW-Authenticate"));
    }

    [TestMethod]
    public async Task Exchange_PublicClientAskingForClientCredentials_IsInvalidClient()
    {
        var harness = new CodeFlowHarness();

        var answer = await harness.ExchangeAsync("grant_type=client_credentials&client_id=pub");

        Assert.Contains("\"error\":\"invalid_client\"", CodeFlowHarness.BodyText(answer));
    }

    [TestMethod]
    public async Task Exchange_NoIssuerKnownYet_Is503AndSpendsNoCode()
    {
        var harness = new CodeFlowHarness();
        var code = CodeFlowHarness.Parameters(await harness.AuthorizeAsync(CodeFlowHarness.Query("pub"), origin: null))["code"];

        var refused = await harness.ExchangeAsync(CodeFlowHarness.ExchangeBody(code), origin: null);
        var answer = await harness.ExchangeAsync(CodeFlowHarness.ExchangeBody(code));

        Assert.AreEqual(503, refused.Status.Code);
        Assert.AreEqual(200, answer.Status.Code);
    }

    [TestMethod]
    public async Task Exchange_ScopeOpenId_AddsAnIdTokenThatVerifiesWithTheJwksKeyAndCarriesOnlyTheScopesClaims()
    {
        var harness = new CodeFlowHarness();
        var code = await harness.CodeAsync("pub", "scope=openid+email&nonce=n-0S6_WzA2Mj");

        var answer = await harness.ExchangeAsync(CodeFlowHarness.ExchangeBody(code));

        using var response = JsonDocument.Parse(CodeFlowHarness.BodyText(answer));
        var idToken = response.RootElement.GetProperty("id_token").GetString()!;
        var verification = Jws.Verify(idToken, harness.IdIssuer.PublicKey);
        using var claims = JsonDocument.Parse(verification.Payload);
        Assert.IsTrue(verification.IsValid);
        Assert.AreEqual("alice", claims.RootElement.GetProperty("sub").GetString());
        Assert.AreEqual("pub", claims.RootElement.GetProperty("aud").GetString());
        Assert.AreEqual(CodeFlowHarness.Origin, claims.RootElement.GetProperty("iss").GetString());
        Assert.AreEqual("n-0S6_WzA2Mj", claims.RootElement.GetProperty("nonce").GetString());
        Assert.AreEqual("alice@example.com", claims.RootElement.GetProperty("email").GetString());
        Assert.IsTrue(claims.RootElement.GetProperty("email_verified").GetBoolean());
        Assert.IsTrue(claims.RootElement.TryGetProperty("at_hash", out _));
        Assert.IsFalse(claims.RootElement.TryGetProperty("name", out _));
        Assert.AreEqual(CodeFlowHarness.Start.ToUnixTimeSeconds(), claims.RootElement.GetProperty("auth_time").GetInt64());
    }

    [TestMethod]
    public async Task Exchange_ScopeOpenIdAndProfile_CarriesTheProfileClaimsAndNoEmail()
    {
        var harness = new CodeFlowHarness();
        var code = await harness.CodeAsync("pub", "scope=openid+profile");

        var answer = await harness.ExchangeAsync(CodeFlowHarness.ExchangeBody(code));

        using var response = JsonDocument.Parse(CodeFlowHarness.BodyText(answer));
        using var claims = JsonDocument.Parse(Jws.Verify(response.RootElement.GetProperty("id_token").GetString()!, harness.IdIssuer.PublicKey).Payload);
        Assert.AreEqual("Alice Example", claims.RootElement.GetProperty("name").GetString());
        Assert.AreEqual("en-US", claims.RootElement.GetProperty("locale").GetString());
        Assert.IsFalse(claims.RootElement.TryGetProperty("email", out _));
        Assert.IsFalse(claims.RootElement.TryGetProperty("nonce", out _));
    }

    [TestMethod]
    public async Task Exchange_ScopeWithoutOpenId_HasNoIdToken_AndOpenIdAloneHasOnlyTheSubject()
    {
        var harness = new CodeFlowHarness();
        var plainCode = await harness.CodeAsync("pub", "scope=email");
        var plain = await harness.ExchangeAsync(CodeFlowHarness.ExchangeBody(plainCode));
        var openIdCode = await harness.CodeAsync("pub", "scope=openid");

        var openId = await harness.ExchangeAsync(CodeFlowHarness.ExchangeBody(openIdCode));

        Assert.DoesNotContain("id_token", CodeFlowHarness.BodyText(plain));
        using var response = JsonDocument.Parse(CodeFlowHarness.BodyText(openId));
        using var claims = JsonDocument.Parse(Jws.Verify(response.RootElement.GetProperty("id_token").GetString()!, harness.IdIssuer.PublicKey).Payload);
        Assert.IsFalse(claims.RootElement.TryGetProperty("email", out _));
        Assert.IsFalse(claims.RootElement.TryGetProperty("name", out _));
    }

    [TestMethod]
    public async Task Exchange_JwtAccessTokens_AreIssuedSeededIntoTheBookAndAcceptedAsBearerLogins()
    {
        var harness = new CodeFlowHarness(jwtAccessTokens: true);
        var code = await harness.CodeAsync("pub", "scope=read");

        var answer = await harness.ExchangeAsync(CodeFlowHarness.ExchangeBody(code));

        using var response = JsonDocument.Parse(CodeFlowHarness.BodyText(answer));
        var accessToken = response.RootElement.GetProperty("access_token").GetString()!;
        Assert.IsTrue(harness.IdIssuer.IsLiveAccessToken(accessToken));
        Assert.IsTrue(harness.Provider.TryAcceptToken(System.Text.Encoding.Latin1.GetBytes(accessToken), out var principal));
        Assert.AreEqual("alice", principal!.Name);
        Assert.AreEqual("pub", principal.ClientId);
    }

    [TestMethod]
    public async Task Exchange_JwtAccessTokenOfAReusedCode_IsRevoked()
    {
        var harness = new CodeFlowHarness(jwtAccessTokens: true);
        var code = await harness.CodeAsync("pub");
        var first = await harness.ExchangeAsync(CodeFlowHarness.ExchangeBody(code));
        using var response = JsonDocument.Parse(CodeFlowHarness.BodyText(first));
        var accessToken = response.RootElement.GetProperty("access_token").GetString()!;

        await harness.ExchangeAsync(CodeFlowHarness.ExchangeBody(code));

        Assert.AreEqual(OAuth2TokenState.Revoked, harness.Tokens.Check(accessToken));
    }

    [TestMethod]
    public async Task Exchange_CodeGrantNotServed_IsUnsupportedGrantType()
    {
        var clients = new OAuth2ClientBook();
        clients.AddPublic("pub");
        var endpoint = new ClientCredentialsTokenEndpoint(clients, new OAuth2TokenBook(new ManualTimeProvider(CodeFlowHarness.Start), new FixedProviderRandom()), 60);
        var fields = new List<KeyValuePair<string, string>> { new("Content-Type", "application/x-www-form-urlencoded") };
        var request = new Surl.HttpServing.HttpRequest("POST", "/oauth2/token", null, fields, new FakeRequestBody("grant_type=authorization_code&client_id=pub"));

        var answer = await endpoint.AnswerAsync(request, CancellationToken.None);

        Assert.Contains("\"error\":\"unsupported_grant_type\"", CodeFlowHarness.BodyText(answer));
    }

    [TestMethod]
    public void Constructor_CodesWithNoIdTokenIssuer_IsRefused()
    {
        var clock = new ManualTimeProvider(CodeFlowHarness.Start);

        Assert.ThrowsExactly<ArgumentException>(() => new ClientCredentialsTokenEndpoint(
            new OAuth2ClientBook(), new OAuth2TokenBook(clock, new FixedProviderRandom()), 60, codes: new OAuth2CodeBook(clock, new FixedProviderRandom())));
    }

    [TestMethod]
    public async Task Discovery_WithTheAuthorizationEndpoint_NamesItAndTheCodeGrantAndPkceMethods()
    {
        var harness = new CodeFlowHarness();
        var plainHarness = new CodeFlowHarness(allowPlain: true);

        using var document = JsonDocument.Parse(CodeFlowHarness.BodyText(await Discover(harness)));
        using var plainDocument = JsonDocument.Parse(CodeFlowHarness.BodyText(await Discover(plainHarness)));

        Assert.AreEqual(CodeFlowHarness.Origin + "/oauth2/authorize", document.RootElement.GetProperty("authorization_endpoint").GetString());
        CollectionAssert.AreEqual(new[] { "client_credentials", "authorization_code" }, Strings(document, "grant_types_supported"));
        CollectionAssert.AreEqual(new[] { "client_secret_basic", "client_secret_post", "none" }, Strings(document, "token_endpoint_auth_methods_supported"));
        CollectionAssert.AreEqual(new[] { "S256" }, Strings(document, "code_challenge_methods_supported"));
        CollectionAssert.AreEqual(new[] { "S256", "plain" }, Strings(plainDocument, "code_challenge_methods_supported"));
        Assert.IsTrue(harness.Provider.Claims("/oauth2/authorize"));
    }

    [TestMethod]
    public async Task Exchange_PlainChallengeWhenAllowed_Succeeds()
    {
        var harness = new CodeFlowHarness(allowPlain: true);
        var query = CodeFlowHarness.Query("pub", PkceTests.AppendixBVerifier).Replace("code_challenge_method=S256", "code_challenge_method=plain", StringComparison.Ordinal);
        var code = CodeFlowHarness.Parameters(await harness.AuthorizeAsync(query))["code"];

        var answer = await harness.ExchangeAsync(CodeFlowHarness.ExchangeBody(code));

        Assert.AreEqual(200, answer.Status.Code);
    }

    private static Task<Surl.HttpServing.HttpAnswer> Discover(CodeFlowHarness harness) =>
        harness.Provider.AnswerAsync(
            new Surl.HttpServing.HttpRequest("GET", "/.well-known/openid-configuration", null, [], new FakeRequestBody(string.Empty)),
            CancellationToken.None,
            CodeFlowHarness.Origin);

    private static string[] Strings(JsonDocument document, string name) =>
        [.. document.RootElement.GetProperty(name).EnumerateArray().Select(element => element.GetString()!)];

    private static void AssertInvalidGrant(Surl.HttpServing.HttpAnswer answer, string code, string verifier)
    {
        var body = CodeFlowHarness.BodyText(answer);
        Assert.AreEqual(400, answer.Status.Code);
        Assert.Contains("\"error\":\"invalid_grant\"", body);
        Assert.DoesNotContain(code, body);
        Assert.DoesNotContain(verifier, body);
    }
}
