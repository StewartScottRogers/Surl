using System.Text;
using System.Text.Json;
using Surl.Api;
using Surl.Protocol.Abstractions;

namespace Surl.Conformance;

/// <summary>
/// The pinned upstream curl build completes each OpenID Connect exchange against a live, in-process
/// <see cref="SurlServer"/> provider on <c>https</c> (ADR-0211 decisions 4 and 5; BL-2640): the discovery document, the
/// JWKS, the authorize request (<c>-D -</c> shows the <c>302</c>, <c>-u</c> signs the user in), the code exchange with a
/// PKCE verifier, the device authorization and its token poll once the test approves through the <c>oauth2</c> store,
/// and a refresh. Upstream curl 8.21.0 has no OpenID Connect option, so every request is made with generic options
/// (<c>-d</c>, <c>-u</c>, <c>-D -</c>). The answers are judged by the RFCs (RFC 6749, RFC 7636, RFC 8628, RFC 8414,
/// OpenID Connect Core and Discovery). The requests curl sends were recorded with <c>Record-CurlExchange.ps1</c> on
/// 2026-12-12 (Fixtures/README.md); each live token case checks that curl sent those bytes again, with the host and the
/// issued values substituted. Inconclusive where no pinned build is installed.
/// </summary>
[TestClass]
[TestCategory("Integration")]
public sealed class UpstreamCurlRunsOpenIdConnectFlowsAgainstSurlTests
{
    private const string RedirectUri = "https://app.example/cb";
    private const string ClientId = "pub";

    // RFC 7636 appendix B.
    private const string Verifier = "dBjftJeZ4CVP-mB92K27uhbUJU1p1r_wW1gFWFOEjXk";
    private const string Challenge = "E9Melhoa2OwvFrEMTJguCHaoeK1t8URWbuGJSstw-cM";

    private const string DeviceGrant = "urn:ietf:params:oauth:grant-type:device_code";

    private readonly List<IDisposable> disposables = [];

    public TestContext TestContext { get; set; } = null!;

    [TestCleanup]
    public void DisposeAuthorities()
    {
        foreach (var disposable in disposables)
        {
            disposable.Dispose();
        }
    }

    [TestMethod]
    public async Task DiscoveryGet_ExitsZeroWithTheRfc8414Document()
    {
        await using var provider = await StartAsync();

        var result = await GetAsync(provider, ".well-known/openid-configuration");

        Assert.AreEqual(0, result.ExitCode, result.StandardError);
        var (headers, body) = SplitHeadersAndBody(result);
        StringAssert.StartsWith(headers, "HTTP/1.1 200");
        StringAssert.Contains(headers.ToLowerInvariant(), "content-type: application/json");
        StringAssert.Contains(headers.ToLowerInvariant(), "cache-control: no-store");
        using var document = JsonDocument.Parse(body);
        var root = document.RootElement;
        var issuer = Issuer(provider);
        Assert.AreEqual(issuer, root.GetProperty("issuer").GetString());
        Assert.AreEqual(issuer + "/oauth2/authorize", root.GetProperty("authorization_endpoint").GetString());
        Assert.AreEqual(issuer + "/oauth2/token", root.GetProperty("token_endpoint").GetString());
        Assert.AreEqual(issuer + "/oauth2/jwks", root.GetProperty("jwks_uri").GetString());
        Assert.AreEqual(issuer + "/oauth2/device", root.GetProperty("device_authorization_endpoint").GetString());
        Assert.AreEqual("code", root.GetProperty("response_types_supported")[0].GetString());
        Assert.AreEqual("public", root.GetProperty("subject_types_supported")[0].GetString());
        Assert.AreEqual("S256", root.GetProperty("code_challenge_methods_supported")[0].GetString());
    }

    [TestMethod]
    public async Task AuthorizationServerMetadataGet_ExitsZeroWithTheSameIssuer()
    {
        await using var provider = await StartAsync();

        var result = await GetAsync(provider, ".well-known/oauth-authorization-server");

        Assert.AreEqual(0, result.ExitCode, result.StandardError);
        using var document = JsonDocument.Parse(SplitHeadersAndBody(result).Body);
        Assert.AreEqual(Issuer(provider), document.RootElement.GetProperty("issuer").GetString());
    }

    [TestMethod]
    public async Task JwksGet_ExitsZeroWithThePublicKeyOnly()
    {
        await using var provider = await StartAsync();

        var result = await GetAsync(provider, "oauth2/jwks");

        Assert.AreEqual(0, result.ExitCode, result.StandardError);
        var (headers, body) = SplitHeadersAndBody(result);
        StringAssert.StartsWith(headers, "HTTP/1.1 200");
        using var document = JsonDocument.Parse(body);
        var key = document.RootElement.GetProperty("keys")[0];
        Assert.AreEqual("EC", key.GetProperty("kty").GetString());
        Assert.AreEqual("sig", key.GetProperty("use").GetString());
        Assert.AreEqual("ES256", key.GetProperty("alg").GetString());
        Assert.AreEqual("P-256", key.GetProperty("crv").GetString());
        Assert.IsFalse(key.TryGetProperty("d", out _), "a JWKS never holds the private scalar");
        Assert.IsTrue(key.TryGetProperty("kid", out _));
    }

    [TestMethod]
    public async Task AuthorizeRequestWithBasicLogin_ExitsZeroAndAnswers302ToTheRedirectUriWithACodeAndState()
    {
        await using var provider = await StartAsync();

        var result = await AuthorizeAsync(provider);

        Assert.AreEqual(0, result.ExitCode, result.StandardError);
        var headers = Encoding.UTF8.GetString(result.StandardOutput);
        StringAssert.StartsWith(headers, "HTTP/1.1 302");
        var location = HeaderOf(headers, "Location");
        StringAssert.StartsWith(location, RedirectUri + "?");
        StringAssert.Contains(location, "state=xyz");
        StringAssert.Contains(location, "code=");
        AssertCurlSentTheRecordedRequest(provider, "oidc-authorize-basic", []);
    }

    [TestMethod]
    public async Task AuthorizeRequestWithoutALogin_ExitsZeroAndAnswers401WithABasicChallenge()
    {
        await using var provider = await StartAsync();

        var result = await PinnedUpstreamCurl.RunAsync(
            TestContext, [.. CurlBase, "-D", "-", "-o", NullDevice, provider.UrlOf(AuthorizePath("xyz"))]);

        Assert.AreEqual(0, result.ExitCode, result.StandardError);
        var headers = Encoding.UTF8.GetString(result.StandardOutput);
        StringAssert.StartsWith(headers, "HTTP/1.1 401");
        StringAssert.Contains(HeaderOf(headers, "WWW-Authenticate"), "Basic");
    }

    [TestMethod]
    public async Task CodeExchangeWithAVerifier_ExitsZeroWithTokensAnIdTokenAndARefreshToken()
    {
        await using var provider = await StartAsync();
        var code = await SignInForACodeAsync(provider);

        var result = await TokenPostAsync(provider, [
            "-d", "grant_type=authorization_code", "-d", "client_id=" + ClientId, "-d", "code=" + code,
            "-d", "redirect_uri=" + Uri.EscapeDataString(RedirectUri), "-d", "code_verifier=" + Verifier]);

        Assert.AreEqual(0, result.ExitCode, result.StandardError);
        var (status, tokens) = StatusAndJson(result);
        Assert.AreEqual("200", status);
        Assert.AreEqual("Bearer", tokens.GetProperty("token_type").GetString());
        Assert.IsGreaterThan(0, tokens.GetProperty("expires_in").GetInt32());
        Assert.IsFalse(string.IsNullOrEmpty(tokens.GetProperty("access_token").GetString()));
        Assert.IsFalse(string.IsNullOrEmpty(tokens.GetProperty("refresh_token").GetString()));
        var claims = JwtPart(tokens.GetProperty("id_token").GetString()!, 1);
        Assert.AreEqual("alice", claims.GetProperty("sub").GetString());
        Assert.AreEqual(ClientId, claims.GetProperty("aud").GetString());
        Assert.AreEqual(Issuer(provider), claims.GetProperty("iss").GetString());
        Assert.AreEqual("n-0S6", claims.GetProperty("nonce").GetString());
        AssertCurlSentTheRecordedRequest(provider, "oidc-code-exchange", new() { ["CODE-0123456789_abc"] = code });
    }

    [TestMethod]
    public async Task CodeExchangeWithAWrongVerifier_ExitsZeroAndAnswers400InvalidGrant()
    {
        await using var provider = await StartAsync();
        var code = await SignInForACodeAsync(provider);

        var result = await TokenPostAsync(provider, [
            "-d", "grant_type=authorization_code", "-d", "client_id=" + ClientId, "-d", "code=" + code,
            "-d", "redirect_uri=" + Uri.EscapeDataString(RedirectUri), "-d", "code_verifier=" + new string('x', 43)]);

        Assert.AreEqual(0, result.ExitCode, result.StandardError);
        var (status, answer) = StatusAndJson(result);
        Assert.AreEqual("400", status);
        Assert.AreEqual("invalid_grant", answer.GetProperty("error").GetString());
    }

    [TestMethod]
    public async Task DeviceAuthorizationThenPollAfterApproval_ExitsZeroWithPendingThenTokens()
    {
        var clock = new AdvanceableClock();
        await using var provider = await StartAsync(clock);

        var authorization = await TokenPostAsync(provider, ["-d", "client_id=" + ClientId, "-d", "scope=openid"], "oauth2/device");
        Assert.AreEqual(0, authorization.ExitCode, authorization.StandardError);
        var (authorizationStatus, device) = StatusAndJson(authorization);
        var deviceCode = device.GetProperty("device_code").GetString()!;
        var userCode = device.GetProperty("user_code").GetString()!;
        Assert.AreEqual("200", authorizationStatus);
        Assert.AreEqual(Issuer(provider) + "/oauth2/device", device.GetProperty("verification_uri").GetString());
        Assert.AreEqual(9, userCode.Length, "RFC 8628 section 6.1: eight characters shown WDJB-MJHT");
        Assert.IsGreaterThan(0, device.GetProperty("expires_in").GetInt32());
        Assert.IsGreaterThan(0, device.GetProperty("interval").GetInt32());
        AssertCurlSentTheRecordedRequest(provider, "oidc-device-authorization", []);

        var pending = await PollAsync(provider, deviceCode);
        var (pendingStatus, pendingAnswer) = StatusAndJson(pending);
        Assert.AreEqual(0, pending.ExitCode, pending.StandardError);
        Assert.AreEqual("400", pendingStatus);
        Assert.AreEqual("authorization_pending", pendingAnswer.GetProperty("error").GetString());

        clock.Advance(TimeSpan.FromSeconds(10));
        await provider.Server.RunStoreOperationAsync(
            new StoreName("oauth2"),
            "approve_device",
            new Dictionary<string, StoreArgumentValue>(StringComparer.Ordinal)
            {
                ["user_code"] = StoreArgumentValue.Text(userCode),
                ["account"] = StoreArgumentValue.Text("alice"),
            },
            TestContext.CancellationToken);
        var approved = await PollAsync(provider, deviceCode);

        Assert.AreEqual(0, approved.ExitCode, approved.StandardError);
        var (approvedStatus, tokens) = StatusAndJson(approved);
        Assert.AreEqual("200", approvedStatus);
        Assert.AreEqual("Bearer", tokens.GetProperty("token_type").GetString());
        Assert.AreEqual("alice", JwtPart(tokens.GetProperty("id_token").GetString()!, 1).GetProperty("sub").GetString());
        Assert.IsTrue(tokens.TryGetProperty("refresh_token", out _));
        AssertCurlSentTheRecordedRequest(provider, "oidc-device-poll", new() { ["DEVICE-0123456789_abc"] = deviceCode });
    }

    [TestMethod]
    public async Task RefreshRequest_ExitsZeroWithNewTokensAndSpendsTheOldRefreshToken()
    {
        await using var provider = await StartAsync();
        var code = await SignInForACodeAsync(provider);
        var first = StatusAndJson(await TokenPostAsync(provider, [
            "-d", "grant_type=authorization_code", "-d", "client_id=" + ClientId, "-d", "code=" + code,
            "-d", "redirect_uri=" + Uri.EscapeDataString(RedirectUri), "-d", "code_verifier=" + Verifier])).Answer;
        var refreshToken = first.GetProperty("refresh_token").GetString()!;

        var refreshed = await RefreshAsync(provider, refreshToken);
        var replayed = await RefreshAsync(provider, refreshToken);

        Assert.AreEqual(0, refreshed.ExitCode, refreshed.StandardError);
        var (status, tokens) = StatusAndJson(refreshed);
        Assert.AreEqual("200", status);
        Assert.AreEqual("Bearer", tokens.GetProperty("token_type").GetString());
        Assert.IsFalse(string.IsNullOrEmpty(tokens.GetProperty("access_token").GetString()));
        Assert.AreNotEqual(refreshToken, tokens.GetProperty("refresh_token").GetString(), "RFC 6749 section 6 with rotation: a new refresh token");
        Assert.AreEqual(0, replayed.ExitCode, replayed.StandardError);
        var (replayStatus, replayAnswer) = StatusAndJson(replayed);
        Assert.AreEqual("400", replayStatus);
        Assert.AreEqual("invalid_grant", replayAnswer.GetProperty("error").GetString());
        AssertCurlSentTheRecordedRequest(provider, "oidc-refresh", new() { ["REFRESH-0123456789_abc"] = refreshToken });
    }

    [TestMethod]
    public async Task TokenRequestFailedWithTheFailOption_ExitsTwentyTwoOnTheRfc5Dot2Error()
    {
        await using var provider = await StartAsync();

        var result = await PinnedUpstreamCurl.RunAsync(
            TestContext, [.. CurlBase, "-f", "-d", "grant_type=refresh_token", "-d", "client_id=" + ClientId, "-d", "refresh_token=nope", provider.UrlOf("oauth2/token")]);

        Assert.AreEqual(22, result.ExitCode);
        StringAssert.Contains(result.StandardError, "400");
    }

    private static string NullDevice => OperatingSystem.IsWindows() ? "NUL" : "/dev/null";

    // The pinned Windows build checks revocation and the test authority publishes none, so each run adds
    // --ssl-no-revoke beside --cacert (ADR-0010); OpenSSL builds ignore it. The pinned Linux and macOS builds
    // carry HTTP/2 and offer h2 in ALPN, so surl answers them in HTTP/2 while the Windows build speaks HTTP/1.1;
    // --http1.1 pins the exchange these tests and their recorded fixtures describe on every platform.
    private string[] CurlBase => ["-sS", "--http1.1", "--ssl-no-revoke", "--cacert", authority!.CaCertificateFile];

    private TestCertificateAuthority? authority;

    private async Task<Provider> StartAsync(TimeProvider? clock = null)
    {
        authority = TestCertificateAuthority.Create();
        disposables.Add(authority);
        var options = new SurlServerOptions
        {
            RecordExchanges = true,
            CertificateFile = authority.ServerCertificateFile,
            KeyFile = authority.ServerKeyFile,
        };
        options.ListenUrls.Add("https://127.0.0.1:0");
        options.Accounts.Add(new SurlAccount("alice", "pw"));
        options.OAuth2PublicClients.Add(ClientId);
        options.OAuth2RedirectUris.Add(new SurlOAuth2RedirectUri(ClientId, RedirectUri));
        options.OAuth2Users.Add(new SurlOAuth2User("alice", new Dictionary<string, string> { ["name"] = "Alice Example" }));
        if (clock is not null)
        {
            options.TimeProvider = clock;
        }

        return new Provider(await SurlServer.StartAsync(options, TestContext.CancellationToken));
    }

    private static string Issuer(Provider provider) => provider.Server.BoundUrl.GetLeftPart(UriPartial.Authority);

    private Task<UpstreamCurlRunResult> GetAsync(Provider provider, string path) =>
        PinnedUpstreamCurl.RunAsync(TestContext, [.. CurlBase, "-i", provider.UrlOf(path)]);

    private static string AuthorizePath(string state) =>
        "oauth2/authorize?response_type=code&client_id=" + ClientId + "&redirect_uri=" + Uri.EscapeDataString(RedirectUri)
        + "&code_challenge=" + Challenge + "&code_challenge_method=S256&state=" + state + "&nonce=n-0S6&scope=openid";

    private Task<UpstreamCurlRunResult> AuthorizeAsync(Provider provider) =>
        PinnedUpstreamCurl.RunAsync(
            TestContext, [.. CurlBase, "-D", "-", "-o", NullDevice, "-u", "alice:pw", provider.UrlOf(AuthorizePath("xyz"))]);

    private async Task<string> SignInForACodeAsync(Provider provider)
    {
        var result = await AuthorizeAsync(provider);
        Assert.AreEqual(0, result.ExitCode, result.StandardError);
        var location = HeaderOf(Encoding.UTF8.GetString(result.StandardOutput), "Location");

        return Uri.UnescapeDataString(location[(location.IndexOf("code=", StringComparison.Ordinal) + 5)..].Split('&')[0]);
    }

    private Task<UpstreamCurlRunResult> TokenPostAsync(Provider provider, string[] formArguments, string path = "oauth2/token") =>
        PinnedUpstreamCurl.RunAsync(TestContext, [.. CurlBase, "-w", "\n%{http_code}", .. formArguments, provider.UrlOf(path)]);

    private Task<UpstreamCurlRunResult> PollAsync(Provider provider, string deviceCode) =>
        TokenPostAsync(provider, ["-d", "grant_type=" + DeviceGrant, "-d", "client_id=" + ClientId, "-d", "device_code=" + deviceCode]);

    private Task<UpstreamCurlRunResult> RefreshAsync(Provider provider, string refreshToken) =>
        TokenPostAsync(provider, ["-d", "grant_type=refresh_token", "-d", "client_id=" + ClientId, "-d", "refresh_token=" + refreshToken]);

    private static (string Status, JsonElement Answer) StatusAndJson(UpstreamCurlRunResult result)
    {
        var text = Encoding.UTF8.GetString(result.StandardOutput);
        var separator = text.LastIndexOf('\n');

        return (text[(separator + 1)..], JsonDocument.Parse(text[..separator]).RootElement);
    }

    private static (string Headers, string Body) SplitHeadersAndBody(UpstreamCurlRunResult result)
    {
        var text = Encoding.UTF8.GetString(result.StandardOutput);
        var separator = text.IndexOf("\r\n\r\n", StringComparison.Ordinal);

        return (text[..separator], text[(separator + 4)..]);
    }

    private static string HeaderOf(string headers, string name) =>
        headers.Split("\r\n").Single(line => line.StartsWith(name + ": ", StringComparison.OrdinalIgnoreCase))[(name.Length + 2)..];

    private static JsonElement JwtPart(string jwt, int index)
    {
        var part = jwt.Split('.')[index].Replace('-', '+').Replace('_', '/');
        part = part.PadRight(part.Length + ((4 - (part.Length % 4)) % 4), '=');

        return JsonDocument.Parse(Convert.FromBase64String(part)).RootElement;
    }

    // What curl sent must be the recorded bytes of the fixture, with the recorder's host and the issued values replaced.
    private static void AssertCurlSentTheRecordedRequest(Provider provider, string fixture, Dictionary<string, string> issuedValues)
    {
        using var stream = typeof(UpstreamCurlRunsOpenIdConnectFlowsAgainstSurlTests).Assembly
            .GetManifestResourceStream($"Fixtures/{fixture}/request.bin")
            ?? throw new InvalidOperationException($"Fixture {fixture} is not embedded.");
        using var reader = new StreamReader(stream, Encoding.Latin1);
        var expected = reader.ReadToEnd();
        var recordedHost = expected.Split("\r\n").Single(line => line.StartsWith("Host: ", StringComparison.Ordinal));
        expected = expected.Replace(recordedHost, $"Host: 127.0.0.1:{provider.Server.BoundUrl.Port}");
        foreach (var (recorded, issued) in issuedValues)
        {
            expected = expected.Replace(recorded, issued);
        }

        expected = FixContentLength(expected);

        var received = provider.Server.Exchanges.Select(exchange => Encoding.Latin1.GetString(exchange.Received)).ToList();
        CollectionAssert.Contains(received, expected, $"curl's request for {fixture} differs from the recorded one.");
    }

    private static string FixContentLength(string request)
    {
        var separator = request.IndexOf("\r\n\r\n", StringComparison.Ordinal);
        var bodyLength = Encoding.Latin1.GetByteCount(request[(separator + 4)..]);

        return bodyLength == 0
            ? request
            : System.Text.RegularExpressions.Regex.Replace(request, @"Content-Length: \d+", $"Content-Length: {bodyLength}");
    }

    private sealed record Provider(SurlServer Server) : IAsyncDisposable
    {
        public string UrlOf(string path) => new Uri(Server.BoundUrl, path).AbsoluteUri;

        public ValueTask DisposeAsync() => Server.DisposeAsync();
    }

    /// <summary>Real time plus a jump the test makes, so the device interval (RFC 8628 section 3.5) passes at once.</summary>
    private sealed class AdvanceableClock : TimeProvider
    {
        private long offsetTicks;

        public void Advance(TimeSpan by) => Interlocked.Add(ref offsetTicks, by.Ticks);

        public override DateTimeOffset GetUtcNow() => base.GetUtcNow().AddTicks(Interlocked.Read(ref offsetTicks));
    }
}
