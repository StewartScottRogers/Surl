using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Surl.Core;
using Surl.Protocol.Abstractions;

namespace Surl.Api;

// BL-2638: the OpenID Connect members of SurlServerOptions (ADR-0211 decision 7) run the discovery document, the code flow with
// PKCE, the device flow approved through the oauth2 store, and a refresh, all through the fake listener.
public sealed partial class SurlServerTests
{
    private const string OidcRedirectUri = "https://app.example/cb";
    private const string OidcIssuer = "http://idp.test";

    // RFC 7636 Appendix B.
    private const string Rfc7636Verifier = "dBjftJeZ4CVP-mB92K27uhbUJU1p1r_wW1gFWFOEjXk";
    private const string Rfc7636Challenge = "E9Melhoa2OwvFrEMTJguCHaoeK1t8URWbuGJSstw-cM";

    private static readonly StoreName OAuth2Store = new("oauth2");

    private static SurlServerOptions OpenIdOptions(ManualTimeProvider clock, string signingKeyPem)
    {
        var options = ApiTestSeams.Options(Http);
        options.OAuth2PublicClients.Add("pub");
        options.OAuth2RedirectUris.Add(new SurlOAuth2RedirectUri("pub", OidcRedirectUri));
        options.OAuth2Users.Add(new SurlOAuth2User("alice", new Dictionary<string, string> { ["name"] = "Alice Example", ["email"] = "alice@example.test" }));
        options.OAuth2SigningKey = signingKeyPem;
        options.OAuth2Issuer = OidcIssuer;
        options.OAuth2TokenFormat = SurlOAuth2TokenFormat.Jwt;
        options.OAuth2RefreshLifetime = TimeSpan.FromHours(2);
        options.OAuth2AllowPlainHttp = true;
        options.AllowPlaintextAuthentication = true;
        options.Accounts.Add(new SurlAccount("alice", "pw"));
        options.TimeProvider = clock;
        return options;
    }

    private static string NewSigningKeyPem()
    {
        using var key = ECDsa.Create(ECCurve.NamedCurves.nistP256);
        return key.ExportPkcs8PrivateKeyPem();
    }

    private static string OidcGet(string target, string? basicCredentials = null) =>
        $"GET {target} HTTP/1.1\r\nHost: 127.0.0.1:{FakeListenerFactory.BoundPort}\r\n"
        + (basicCredentials is null ? string.Empty : $"Authorization: Basic {Convert.ToBase64String(Encoding.UTF8.GetBytes(basicCredentials))}\r\n")
        + "Connection: close\r\n\r\n";

    private static string OidcPost(string target, string form) =>
        $"POST {target} HTTP/1.1\r\nHost: 127.0.0.1:{FakeListenerFactory.BoundPort}\r\n"
        + $"Content-Type: application/x-www-form-urlencoded\r\nContent-Length: {form.Length}\r\nConnection: close\r\n\r\n{form}";

    private static string BodyOf(string reply) => reply[(reply.IndexOf("\r\n\r\n", StringComparison.Ordinal) + 4)..];

    private static JsonElement JsonBodyOf(string reply) => JsonDocument.Parse(BodyOf(reply)).RootElement;

    private static JsonElement JwtPart(string jwt, int index)
    {
        var part = jwt.Split('.')[index].Replace('-', '+').Replace('_', '/');
        part = part.PadRight(part.Length + ((4 - (part.Length % 4)) % 4), '=');

        return JsonDocument.Parse(Convert.FromBase64String(part)).RootElement;
    }

    private async Task<string> SignInForACodeAsync(ApiTestSeams seams)
    {
        var target = "/oauth2/authorize?response_type=code&client_id=pub&redirect_uri=" + Uri.EscapeDataString(OidcRedirectUri)
            + $"&code_challenge={Rfc7636Challenge}&code_challenge_method=S256&state=xyz&nonce=n-0S6&scope=openid%20profile%20email";
        var reply = await ServeAsync(seams, "http", OidcGet(target, "alice:pw"));
        var location = reply.Split("\r\n").Single(line => line.StartsWith("Location: ", StringComparison.Ordinal));

        StringAssert.StartsWith(reply, "HTTP/1.1 302 ");
        StringAssert.StartsWith(location, "Location: " + OidcRedirectUri + "?");
        StringAssert.Contains(location, "state=xyz");
        return Uri.UnescapeDataString(location[(location.IndexOf("code=", StringComparison.Ordinal) + 5)..].Split('&')[0]);
    }

    [TestMethod]
    public async Task StartAsync_OpenIdConnectMembers_ServeDiscoveryAndAJwksOfTheGivenKey()
    {
        var seams = new ApiTestSeams();
        await using var server = await SurlServer.StartAsync(OpenIdOptions(new ManualTimeProvider(), NewSigningKeyPem()), seams.Host, TestContext.CancellationToken);

        var discovery = JsonBodyOf(await ServeAsync(seams, "http", OidcGet("/.well-known/openid-configuration")));
        var jwks = JsonBodyOf(await ServeAsync(seams, "http", OidcGet("/oauth2/jwks")));

        Assert.AreEqual(OidcIssuer, discovery.GetProperty("issuer").GetString());
        Assert.AreEqual(OidcIssuer + "/oauth2/authorize", discovery.GetProperty("authorization_endpoint").GetString());
        Assert.AreEqual(OidcIssuer + "/oauth2/device", discovery.GetProperty("device_authorization_endpoint").GetString());
        Assert.AreEqual(1, discovery.GetProperty("code_challenge_methods_supported").GetArrayLength());
        Assert.AreEqual("ES256", jwks.GetProperty("keys")[0].GetProperty("alg").GetString());
    }

    [TestMethod]
    public async Task StartAsync_OpenIdConnectMembers_RunTheCodeFlowWithPkceAndARefresh()
    {
        var seams = new ApiTestSeams();
        await using var server = await SurlServer.StartAsync(OpenIdOptions(new ManualTimeProvider(), NewSigningKeyPem()), seams.Host, TestContext.CancellationToken);
        var jwks = JsonBodyOf(await ServeAsync(seams, "http", OidcGet("/oauth2/jwks")));

        var code = await SignInForACodeAsync(seams);
        var tokens = JsonBodyOf(await ServeAsync(seams, "http", OidcPost(
            "/oauth2/token",
            $"grant_type=authorization_code&client_id=pub&code={Uri.EscapeDataString(code)}&redirect_uri={Uri.EscapeDataString(OidcRedirectUri)}&code_verifier={Rfc7636Verifier}")));
        var idToken = tokens.GetProperty("id_token").GetString()!;
        var accessToken = tokens.GetProperty("access_token").GetString()!;
        var refreshed = JsonBodyOf(await ServeAsync(seams, "http", OidcPost(
            "/oauth2/token", $"grant_type=refresh_token&client_id=pub&refresh_token={Uri.EscapeDataString(tokens.GetProperty("refresh_token").GetString()!)}")));

        var claims = JwtPart(idToken, 1);
        Assert.AreEqual("alice", claims.GetProperty("sub").GetString());
        Assert.AreEqual("Alice Example", claims.GetProperty("name").GetString());
        Assert.AreEqual("alice@example.test", claims.GetProperty("email").GetString());
        Assert.AreEqual("n-0S6", claims.GetProperty("nonce").GetString());
        Assert.AreEqual(OidcIssuer, claims.GetProperty("iss").GetString());
        Assert.AreEqual("pub", claims.GetProperty("aud").GetString());
        Assert.AreEqual(jwks.GetProperty("keys")[0].GetProperty("kid").GetString(), JwtPart(idToken, 0).GetProperty("kid").GetString());
        Assert.AreEqual(2, accessToken.Count(character => character == '.'));
        Assert.AreEqual("at+jwt", JwtPart(accessToken, 0).GetProperty("typ").GetString());
        Assert.AreEqual(2, refreshed.GetProperty("access_token").GetString()!.Count(character => character == '.'));
        Assert.AreNotEqual(tokens.GetProperty("refresh_token").GetString(), refreshed.GetProperty("refresh_token").GetString());
    }

    [TestMethod]
    public async Task StartAsync_OpenIdConnectMembers_RunTheDeviceFlowApprovedThroughTheStore()
    {
        var seams = new ApiTestSeams();
        var clock = new ManualTimeProvider();
        await using var server = await SurlServer.StartAsync(OpenIdOptions(clock, NewSigningKeyPem()), seams.Host, TestContext.CancellationToken);

        var device = JsonBodyOf(await ServeAsync(seams, "http", OidcPost("/oauth2/device", "client_id=pub&scope=openid")));
        var deviceCode = Uri.EscapeDataString(device.GetProperty("device_code").GetString()!);
        var pollForm = $"grant_type={Uri.EscapeDataString("urn:ietf:params:oauth:grant-type:device_code")}&client_id=pub&device_code={deviceCode}";
        var pending = await ServeAsync(seams, "http", OidcPost("/oauth2/token", pollForm));
        clock.Advance(TimeSpan.FromSeconds(6));
        var approved = await server.RunStoreOperationAsync(
            OAuth2Store,
            "approve_device",
            StoreArguments(
                ("user_code", StoreArgumentValue.Text(device.GetProperty("user_code").GetString()!)),
                ("account", StoreArgumentValue.Text("alice"))),
            TestContext.CancellationToken);
        var tokens = JsonBodyOf(await ServeAsync(seams, "http", OidcPost("/oauth2/token", pollForm)));

        StringAssert.StartsWith(pending, "HTTP/1.1 400 ");
        Assert.AreEqual("authorization_pending", JsonBodyOf(pending).GetProperty("error").GetString());
        Assert.AreEqual("approve_device", approved.Operation);
        Assert.AreEqual(OidcIssuer + "/oauth2/device", device.GetProperty("verification_uri").GetString());
        Assert.AreEqual("alice", JwtPart(tokens.GetProperty("id_token").GetString()!, 1).GetProperty("sub").GetString());
        Assert.IsTrue(tokens.TryGetProperty("refresh_token", out _));
    }

    [TestMethod]
    public async Task StartAsync_OAuth2SeedAndPlainPkce_WarnWithoutWritingTheSeed()
    {
        var seams = new ApiTestSeams();
        var log = new StringWriter();
        var options = OpenIdOptions(new ManualTimeProvider(), NewSigningKeyPem());
        options.OAuth2AllowPlainPkce = true;
        options.OAuth2Seed = 424242;
        options.Log = log;

        await using var server = await SurlServer.StartAsync(options, seams.Host, TestContext.CancellationToken);

        StringAssert.Contains(log.ToString(), "surl: warning: --oauth2-allow-plain-pkce");
        StringAssert.Contains(log.ToString(), "surl: warning: --oauth2-seed makes every OAuth 2.0 token and key predictable");
        Assert.DoesNotContain("424242", log.ToString());
    }

    [TestMethod]
    public async Task StartAsync_ASigningKeyThatIsNoKey_IsRefusedWithoutEchoingTheText()
    {
        var seams = new ApiTestSeams();
        var options = OpenIdOptions(new ManualTimeProvider(), "TOP-SECRET-KEY-TEXT");

        var exception = await Assert.ThrowsExactlyAsync<SurlServerStartException>(
            () => SurlServer.StartAsync(options, seams.Host, TestContext.CancellationToken));

        Assert.AreEqual(SurlExitCode.CertificateProblem, exception.ExitCode);
        Assert.DoesNotContain("TOP-SECRET", string.Concat(exception.Lines) + exception.Message);
    }

    [TestMethod]
    public async Task StartAsync_AUserNamingNoAccount_IsRefusedAsFailedInit()
    {
        var seams = new ApiTestSeams();
        var options = OpenIdOptions(new ManualTimeProvider(), NewSigningKeyPem());
        options.OAuth2Users.Add(new SurlOAuth2User("ghost"));

        var exception = await Assert.ThrowsExactlyAsync<SurlServerStartException>(
            () => SurlServer.StartAsync(options, seams.Host, TestContext.CancellationToken));

        Assert.AreEqual(SurlExitCode.FailedInit, exception.ExitCode);
    }
}
