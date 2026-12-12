namespace Surl.OpenIdProvider;

/// <summary>
/// RFC 6749 sections 4.1.1 and 4.1.2 with the errors of 4.1.2.1, and RFC 7636 sections 4.2 to 4.4, for the endpoint ADR-0211
/// decision 5 describes: no page, the user named by HTTP Basic, and a redirect with a code.
/// </summary>
[TestClass]
public sealed class OAuth2AuthorizationEndpointTests
{
    [TestMethod]
    public async Task Answer_ValidRequest_Redirects302WithTheCodeAndTheClientsState()
    {
        var harness = new CodeFlowHarness();

        var answer = await harness.AuthorizeAsync(CodeFlowHarness.Query());

        Assert.AreEqual(302, answer.Status.Code);
        Assert.AreEqual($"{CodeFlowHarness.RedirectUri}?code={FixedProviderRandom.FirstThirtyTwoBytesBase64Url}&state=xyz", CodeFlowHarness.Field(answer, "Location"));
        Assert.AreEqual("no-store", CodeFlowHarness.Field(answer, "Cache-Control"));
        Assert.AreEqual("no-cache", CodeFlowHarness.Field(answer, "Pragma"));
        Assert.AreEqual("0", CodeFlowHarness.Field(answer, "Content-Length"));
        Assert.IsFalse(answer.IsRefusal);
    }

    [TestMethod]
    public async Task Answer_ValidRequest_RecordsTheCodeInTheBookWithoutItsValue()
    {
        var harness = new CodeFlowHarness();

        await harness.AuthorizeAsync(CodeFlowHarness.Query(extra: "scope=read"));
        var codes = harness.Codes.List();

        Assert.HasCount(1, codes);
        Assert.AreEqual(new OAuth2CodeSummary("code-1", "app", "alice", "read", OAuth2CodeState.Pending), codes[0]);
    }

    [TestMethod]
    public async Task Answer_NoStateAndARedirectUriWithAQuery_AddsNoStateAndJoinsWithAnAmpersand()
    {
        var harness = new CodeFlowHarness();
        harness.Clients.AddRedirectUri("app", "https://app.example/cb?tenant=1");
        var query = $"response_type=code&client_id=app&redirect_uri={Uri.EscapeDataString("https://app.example/cb?tenant=1")}&code_challenge={PkceTests.AppendixBChallenge}&code_challenge_method=S256";

        var answer = await harness.AuthorizeAsync(query);

        Assert.AreEqual($"https://app.example/cb?tenant=1&code={FixedProviderRandom.FirstThirtyTwoBytesBase64Url}", CodeFlowHarness.Field(answer, "Location"));
    }

    [TestMethod]
    public async Task Answer_StateWithReservedCharacters_IsEncodedInTheLocation()
    {
        var harness = new CodeFlowHarness();

        var answer = await harness.AuthorizeAsync(CodeFlowHarness.Query(extra: "state=a%26b%20c").Replace("state=xyz&", string.Empty, StringComparison.Ordinal));

        Assert.AreEqual("a&b c", CodeFlowHarness.Parameters(answer)["state"]);
        Assert.Contains("state=a%26b%20c", CodeFlowHarness.Field(answer, "Location")!);
    }

    [TestMethod]
    [DataRow("client_id=app&code_challenge=x", "no redirect_uri")]
    [DataRow("redirect_uri=https%3A%2F%2Fapp.example%2Fcb", "no client_id")]
    [DataRow("client_id=ghost&redirect_uri=https%3A%2F%2Fapp.example%2Fcb", "unknown client")]
    [DataRow("client_id=app&redirect_uri=https%3A%2F%2Fapp.example%2Fcb%2F", "trailing slash")]
    [DataRow("client_id=app&redirect_uri=https%3A%2F%2Fapp.example%2Fother", "unregistered")]
    [DataRow("client_id=app&client_id=pub&redirect_uri=https%3A%2F%2Fapp.example%2Fcb", "repeated parameter")]
    public async Task Answer_UnknownClientOrUnregisteredRedirectUri_Is400WithNoRedirect(string query, string why)
    {
        var harness = new CodeFlowHarness();

        var answer = await harness.AuthorizeAsync(query);

        Assert.AreEqual(400, answer.Status.Code, why);
        Assert.IsNull(CodeFlowHarness.Field(answer, "Location"), why);
        Assert.IsEmpty(harness.Codes.List(), why);
    }

    [TestMethod]
    [DataRow("response_type=token", "unsupported_response_type")]
    [DataRow("response_type=code&code_challenge_method=S256", "invalid_request")]
    [DataRow("response_type=code&code_challenge=short&code_challenge_method=S256", "invalid_request")]
    [DataRow("response_type=code&code_challenge=E9Melhoa2OwvFrEMTJguCHaoeK1t8URWbuGJSstw-cM", "invalid_request")]
    [DataRow("response_type=code&code_challenge=E9Melhoa2OwvFrEMTJguCHaoeK1t8URWbuGJSstw-cM&code_challenge_method=plain", "invalid_request")]
    [DataRow("response_type=code&code_challenge=E9Melhoa2OwvFrEMTJguCHaoeK1t8URWbuGJSstw-cM&code_challenge_method=S512", "invalid_request")]
    [DataRow("response_type=code&code_challenge=E9Melhoa2OwvFrEMTJguCHaoeK1t8URWbuGJSstw-cM&code_challenge_method=S256&scope=a%22b", "invalid_scope")]
    [DataRow("", "invalid_request")]
    public async Task Answer_BadParameter_RedirectsWithTheErrorAndState(string extra, string error)
    {
        var harness = new CodeFlowHarness();
        var query = $"client_id=app&redirect_uri={Uri.EscapeDataString(CodeFlowHarness.RedirectUri)}&state=xyz" + (extra.Length == 0 ? string.Empty : "&" + extra);

        var answer = await harness.AuthorizeAsync(query);

        Assert.AreEqual(302, answer.Status.Code);
        Assert.AreEqual($"{CodeFlowHarness.RedirectUri}?error={error}&state=xyz", CodeFlowHarness.Field(answer, "Location"));
        Assert.IsEmpty(harness.Codes.List());
    }

    [TestMethod]
    public async Task Answer_PlainChallengeAllowed_IssuesTheCodeWithoutAMethodToo()
    {
        var harness = new CodeFlowHarness(allowPlain: true);
        var query = $"response_type=code&client_id=app&redirect_uri={Uri.EscapeDataString(CodeFlowHarness.RedirectUri)}&code_challenge={PkceTests.AppendixBVerifier}";

        var answer = await harness.AuthorizeAsync(query);

        Assert.IsTrue(harness.Authorization.AllowsPlainChallenge);
        Assert.AreEqual(FixedProviderRandom.FirstThirtyTwoBytesBase64Url, CodeFlowHarness.Parameters(answer)["code"]);
    }

    [TestMethod]
    public async Task Answer_NoCredentials_Is401WithABasicChallengeAndNoCode()
    {
        var harness = new CodeFlowHarness();

        var answer = await harness.AuthorizeAsync(CodeFlowHarness.Query(), authorization: null);

        Assert.AreEqual(401, answer.Status.Code);
        Assert.AreEqual("Basic realm=\"oauth2\"", CodeFlowHarness.Field(answer, "WWW-Authenticate"));
        Assert.IsEmpty(harness.Codes.List());
    }

    [TestMethod]
    [DataRow("Basic YWxpY2U6d3Jvbmc=")]
    [DataRow("Basic Ym9iOnB3")]
    [DataRow("Bearer abc")]
    [DataRow("Basic !!!")]
    public async Task Answer_LoginRefused_RedirectsWithAccessDeniedAndState(string authorization)
    {
        var harness = new CodeFlowHarness();

        var answer = await harness.AuthorizeAsync(CodeFlowHarness.Query(), authorization);

        Assert.AreEqual(302, answer.Status.Code);
        Assert.AreEqual($"{CodeFlowHarness.RedirectUri}?error=access_denied&state=xyz", CodeFlowHarness.Field(answer, "Location"));
        Assert.IsEmpty(harness.Codes.List());
    }

    [TestMethod]
    public async Task Answer_NoQueryAtAll_Is400WithNoRedirect()
    {
        var harness = new CodeFlowHarness();
        var request = new Surl.HttpServing.HttpRequest("GET", "/oauth2/authorize", null, [], new FakeRequestBody(string.Empty));

        var answer = await harness.Provider.AnswerAsync(request, CancellationToken.None, CodeFlowHarness.Origin);

        Assert.AreEqual(400, answer.Status.Code);
    }

    [TestMethod]
    public async Task Answer_PostMethod_Is405WithAllowGet()
    {
        var harness = new CodeFlowHarness();

        var answer = await harness.AuthorizeAsync(CodeFlowHarness.Query(), method: "POST");

        Assert.AreEqual(405, answer.Status.Code);
        Assert.AreEqual("GET", CodeFlowHarness.Field(answer, "Allow"));
    }

    [TestMethod]
    public async Task Answer_RequestWithAnAnnouncedBody_LeavesItUnread()
    {
        var harness = new CodeFlowHarness();
        var request = new Surl.HttpServing.HttpRequest("GET", "/oauth2/authorize?" + CodeFlowHarness.Query(), null, [], new FakeRequestBody("x"));

        var answer = await harness.Provider.AnswerAsync(request, CancellationToken.None, CodeFlowHarness.Origin);

        Assert.IsTrue(answer.LeavesRequestBodyUnread);
    }

    [TestMethod]
    public void Claims_AuthorizePath_IsClaimedOnlyWhenTheProviderHasTheEndpoint()
    {
        var withEndpoint = new CodeFlowHarness();
        var without = new CodeFlowHarness(withAuthorization: false);

        Assert.IsTrue(withEndpoint.Provider.Claims("/oauth2/authorize"));
        Assert.IsFalse(without.Provider.Claims("/oauth2/authorize"));
        Assert.IsFalse(withEndpoint.Provider.Claims("/oauth2/authorize/x"));
    }
}
