using System.Text.Json;

namespace Surl.OpenIdProvider;

/// <summary>
/// RFC 8628 sections 3.1 to 3.5 through the endpoints the HTTP server hosts: the device authorization request and the token polls.
/// </summary>
[TestClass]
public sealed class DeviceAuthorizationFlowTests
{
    private const string Token = FixedProviderRandom.FirstThirtyTwoBytesBase64Url;

    [TestMethod]
    public async Task Ask_AConfidentialClient_GetsTheSection32Members()
    {
        var harness = new DeviceFlowHarness();

        var answer = await harness.AskAsync("scope=read", DeviceFlowHarness.BasicApp);

        Assert.AreEqual(200, answer.Status.Code);
        var json = JsonDocument.Parse(CodeFlowHarness.BodyText(answer)).RootElement;
        Assert.AreEqual(43, json.GetProperty("device_code").GetString()!.Length);
        Assert.AreEqual("BCDF-GHJK", json.GetProperty("user_code").GetString());
        Assert.AreEqual("https://127.0.0.1:8443/oauth2/device", json.GetProperty("verification_uri").GetString());
        Assert.AreEqual(600, json.GetProperty("expires_in").GetInt32());
        Assert.AreEqual(5, json.GetProperty("interval").GetInt32());
        Assert.AreEqual("no-store", CodeFlowHarness.Field(answer, "Cache-Control"));
    }

    [TestMethod]
    public async Task Ask_APublicClientWithClientIdAlone_IsAnswered()
    {
        var harness = new DeviceFlowHarness();

        var answer = await harness.AskAsync("client_id=pub");

        Assert.AreEqual(200, answer.Status.Code);
        Assert.AreEqual("pub", harness.Devices.List().Single().ClientId);
    }

    [TestMethod]
    public async Task Ask_ABadClientOrScopeOrForm_IsTheSection52Error()
    {
        var harness = new DeviceFlowHarness();

        var wrongSecret = await harness.AskAsync(string.Empty, DeviceFlowHarness.BasicWrong);
        var noClient = await harness.AskAsync("client_id=nobody");
        var badScope = await harness.AskAsync("scope=%22bad", DeviceFlowHarness.BasicApp);
        var notAForm = await harness.AskAsync(string.Empty, DeviceFlowHarness.BasicApp, contentType: "application/json");

        Assert.AreEqual(401, wrongSecret.Status.Code);
        Assert.IsNotNull(CodeFlowHarness.Field(wrongSecret, "WWW-Authenticate"));
        Assert.AreEqual("invalid_client", DeviceFlowHarness.ErrorOf(wrongSecret));
        Assert.AreEqual(400, noClient.Status.Code);
        Assert.AreEqual("invalid_client", DeviceFlowHarness.ErrorOf(noClient));
        Assert.AreEqual("invalid_scope", DeviceFlowHarness.ErrorOf(badScope));
        Assert.AreEqual("invalid_request", DeviceFlowHarness.ErrorOf(notAForm));
        Assert.IsEmpty(harness.Devices.List());
    }

    [TestMethod]
    public async Task Ask_WithNoIssuerKnownYet_Is503()
    {
        var harness = new DeviceFlowHarness();

        var answer = await harness.AskAsync(string.Empty, DeviceFlowHarness.BasicApp, origin: null);

        Assert.AreEqual(503, answer.Status.Code);
        Assert.IsEmpty(harness.Devices.List());
    }

    [TestMethod]
    public async Task VerificationUri_AGet_AnswersTheFixedNoteAndOtherMethodsAreRefused()
    {
        var harness = new DeviceFlowHarness();

        var note = await harness.SendAsync("GET", "/oauth2/device", string.Empty, null, DeviceFlowHarness.Origin);
        var put = await harness.SendAsync("PUT", "/oauth2/device", string.Empty, null, DeviceFlowHarness.Origin);

        Assert.AreEqual(200, note.Status.Code);
        Assert.AreEqual(OAuth2DeviceAuthorizationEndpoint.VerificationNote, CodeFlowHarness.BodyText(note));
        Assert.AreEqual("text/plain; charset=utf-8", CodeFlowHarness.Field(note, "Content-Type"));
        Assert.AreEqual(405, put.Status.Code);
        Assert.AreEqual("GET, POST", CodeFlowHarness.Field(put, "Allow"));
    }

    [TestMethod]
    public async Task Poll_BeforeApproval_IsAuthorizationPendingThenSlowDownThenExpiredOnTheInjectedClock()
    {
        var harness = new DeviceFlowHarness();
        var (deviceCode, _) = await harness.IssueAsync();

        var pending = await harness.PollAsync(deviceCode);
        var tooFast = await harness.PollAsync(deviceCode);
        harness.Clock.Advance(TimeSpan.FromSeconds(OAuth2DeviceCodeBook.DeviceCodeLifetimeSeconds));
        var expired = await harness.PollAsync(deviceCode);

        Assert.AreEqual(400, pending.Status.Code);
        Assert.AreEqual("authorization_pending", DeviceFlowHarness.ErrorOf(pending));
        Assert.AreEqual("slow_down", DeviceFlowHarness.ErrorOf(tooFast));
        Assert.AreEqual("expired_token", DeviceFlowHarness.ErrorOf(expired));
    }

    [TestMethod]
    public async Task Poll_AfterApproveDevice_GetsTokensOnceAndTheScopeTheClientAskedFor()
    {
        var harness = new DeviceFlowHarness();
        var (deviceCode, userCode) = await harness.IssueAsync("scope=read");
        harness.Devices.Decide(userCode, approve: true, subject: "alice");

        var tokens = await harness.PollAsync(deviceCode);
        var again = await harness.PollAsync(deviceCode);

        Assert.AreEqual(200, tokens.Status.Code);
        Assert.AreEqual($$"""{"access_token":"{{Token}}","token_type":"Bearer","expires_in":3600,"scope":"read"}""", CodeFlowHarness.BodyText(tokens));
        Assert.AreEqual("alice", harness.Tokens.Lookup(Token).Principal!.Name);
        Assert.AreEqual("invalid_grant", DeviceFlowHarness.ErrorOf(again));
    }

    [TestMethod]
    public async Task Poll_AfterApproveDeviceWithNoAccount_GetsATokenForTheClientAndAPublicClientPollsWithClientIdAlone()
    {
        var harness = new DeviceFlowHarness();
        var answer = await harness.AskAsync("client_id=pub");
        var deviceCode = JsonDocument.Parse(CodeFlowHarness.BodyText(answer)).RootElement.GetProperty("device_code").GetString()!;
        harness.Devices.Decide(harness.Devices.List()[0].UserCode, approve: true, subject: null);

        var tokens = await harness.PollAsync(deviceCode, authorization: null, extra: "&client_id=pub");

        Assert.AreEqual(200, tokens.Status.Code);
        Assert.AreEqual("pub", harness.Tokens.Lookup(Token).Principal!.Name);
    }

    [TestMethod]
    public async Task Poll_AfterDenyDevice_IsAccessDenied()
    {
        var harness = new DeviceFlowHarness();
        var (deviceCode, userCode) = await harness.IssueAsync();
        harness.Devices.Decide(userCode, approve: false, subject: null);

        var denied = await harness.PollAsync(deviceCode);

        Assert.AreEqual("access_denied", DeviceFlowHarness.ErrorOf(denied));
        Assert.AreEqual(OAuth2TokenState.Unknown, harness.Tokens.Check(Token));
    }

    [TestMethod]
    public async Task Poll_NoDeviceCodeOrAnUnknownOneOrAnotherClientsOrBadClientAuth_IsRefused()
    {
        var harness = new DeviceFlowHarness();
        var (deviceCode, _) = await harness.IssueAsync();

        var none = await harness.SendAsync("POST", "/oauth2/token", DeviceFlowHarness.DeviceGrant, DeviceFlowHarness.BasicApp, DeviceFlowHarness.Origin);
        var unknown = await harness.PollAsync("nope");
        var otherClient = await harness.PollAsync(deviceCode, authorization: null, extra: "&client_id=pub");
        var wrongSecret = await harness.PollAsync(deviceCode, DeviceFlowHarness.BasicWrong);

        Assert.AreEqual("invalid_request", DeviceFlowHarness.ErrorOf(none));
        Assert.AreEqual("invalid_grant", DeviceFlowHarness.ErrorOf(unknown));
        Assert.AreEqual("invalid_grant", DeviceFlowHarness.ErrorOf(otherClient));
        Assert.AreEqual("invalid_client", DeviceFlowHarness.ErrorOf(wrongSecret));
        Assert.AreEqual(401, wrongSecret.Status.Code);
    }

    [TestMethod]
    public async Task Poll_AnEndpointThatServesNoDevices_IsUnsupportedGrantType()
    {
        var harness = new DeviceFlowHarness(servesDevices: false);

        var answer = await harness.PollAsync("any");

        Assert.AreEqual("unsupported_grant_type", DeviceFlowHarness.ErrorOf(answer));
        Assert.IsFalse(harness.Provider.Claims("/oauth2/device"));
        Assert.IsNull(harness.Provider.Devices);
    }

    [TestMethod]
    public async Task Poll_JwtAccessTokensWithNoIssuerKnown_Is503ButWithOneTheTokenIsASignedJwt()
    {
        var harness = new DeviceFlowHarness(jwtAccessTokens: true);
        var issuedCode = harness.Devices.Issue("app", null);
        var deviceCode = issuedCode.DeviceCode;
        harness.Devices.Decide(issuedCode.UserCode, approve: true, subject: "alice");

        var noIssuer = await harness.PollAsync(deviceCode, origin: null);
        var issued = await harness.PollAsync(deviceCode);

        Assert.AreEqual(503, noIssuer.Status.Code);
        Assert.AreEqual(200, issued.Status.Code);
        var accessToken = JsonDocument.Parse(CodeFlowHarness.BodyText(issued)).RootElement.GetProperty("access_token").GetString()!;
        Assert.HasCount(3, accessToken.Split('.'));
        Assert.AreEqual(OAuth2TokenState.Live, harness.Tokens.Check(accessToken));
    }

    [TestMethod]
    public async Task Poll_AnOpenIdScopeWithAnIdTokenSigner_AddsAnIdToken()
    {
        var harness = new DeviceFlowHarness(signIdTokens: true);
        var (deviceCode, userCode) = await harness.IssueAsync("scope=openid");
        var (plainCode, plainUser) = await harness.IssueAsync("scope=read");
        harness.Devices.Decide(userCode, approve: true, subject: "alice");
        harness.Devices.Decide(plainUser, approve: true, subject: "alice");

        var withIdToken = JsonDocument.Parse(CodeFlowHarness.BodyText(await harness.PollAsync(deviceCode))).RootElement;
        var withoutIdToken = JsonDocument.Parse(CodeFlowHarness.BodyText(await harness.PollAsync(plainCode))).RootElement;

        Assert.HasCount(3, withIdToken.GetProperty("id_token").GetString()!.Split('.'));
        Assert.IsFalse(withoutIdToken.TryGetProperty("id_token", out _));
    }

    [TestMethod]
    public async Task Discovery_ADeviceEndpoint_NamesItAndTheDeviceGrantAndPublicClients()
    {
        var harness = new DeviceFlowHarness();

        var text = CodeFlowHarness.BodyText(await harness.SendAsync("GET", "/.well-known/openid-configuration", string.Empty, null, DeviceFlowHarness.Origin));

        var document = JsonDocument.Parse(text).RootElement;
        Assert.AreEqual(DeviceFlowHarness.Origin + "/oauth2/device", document.GetProperty("device_authorization_endpoint").GetString());
        CollectionAssert.AreEqual(
            new[] { "client_credentials", "urn:ietf:params:oauth:grant-type:device_code" },
            document.GetProperty("grant_types_supported").EnumerateArray().Select(grant => grant.GetString()).ToArray());
        Assert.AreEqual(3, document.GetProperty("token_endpoint_auth_methods_supported").GetArrayLength());
    }

    [TestMethod]
    public async Task Discovery_ADeviceEndpointBesideTheCodeGrant_NamesBothGrants()
    {
        var clock = new ManualTimeProvider(DeviceFlowHarness.Start);
        var clients = new OAuth2ClientBook();
        var tokens = new OAuth2TokenBook(clock, new FixedProviderRandom());
        var issuer = new OAuth2JwtIssuer(clock, new FixedProviderRandom());
        var codes = new OAuth2CodeBook(clock, new FixedProviderRandom());
        var devices = new OAuth2DeviceCodeBook(clock, new SequentialProviderRandom());
        var endpoint = new ClientCredentialsTokenEndpoint(clients, tokens, 60, null, codes, issuer, devices);
        var provider = new OpenIdProvider(
            endpoint,
            tokens,
            authorization: new OAuth2AuthorizationEndpoint(clients, codes, new FakeUserDirectory(), clock, false),
            device: new OAuth2DeviceAuthorizationEndpoint(clients, devices));
        var request = new Surl.HttpServing.HttpRequest("GET", "/.well-known/openid-configuration", null, [], new FakeRequestBody(string.Empty));

        var text = CodeFlowHarness.BodyText(await provider.AnswerAsync(request, CancellationToken.None, DeviceFlowHarness.Origin));

        CollectionAssert.AreEqual(
            new[] { "client_credentials", "authorization_code", "urn:ietf:params:oauth:grant-type:device_code" },
            JsonDocument.Parse(text).RootElement.GetProperty("grant_types_supported").EnumerateArray().Select(grant => grant.GetString()).ToArray());
    }

    [TestMethod]
    public async Task Poll_AnIdTokenSignerWithNoIssuerKnown_Is503()
    {
        var harness = new DeviceFlowHarness(signIdTokens: true);
        var issued = harness.Devices.Issue("app", "openid");
        harness.Devices.Decide(issued.UserCode, approve: true, subject: "alice");

        var answer = await harness.PollAsync(issued.DeviceCode, origin: null);

        Assert.AreEqual(503, answer.Status.Code);
    }

    [TestMethod]
    public void Claims_ADeviceEndpoint_ClaimsItsPathAndNoOther()
    {
        var harness = new DeviceFlowHarness();

        Assert.IsTrue(harness.Provider.Claims("/oauth2/device"));
        Assert.IsFalse(harness.Provider.Claims("/elsewhere"));
    }

    [TestMethod]
    public async Task Poll_AnOpenIdScopeWithNoIdTokenSigner_AddsNoIdToken()
    {
        var harness = new DeviceFlowHarness();
        var (deviceCode, userCode) = await harness.IssueAsync("scope=openid");
        harness.Devices.Decide(userCode, approve: true, subject: "alice");

        var answer = JsonDocument.Parse(CodeFlowHarness.BodyText(await harness.PollAsync(deviceCode))).RootElement;

        Assert.IsFalse(answer.TryGetProperty("id_token", out _));
    }
}
