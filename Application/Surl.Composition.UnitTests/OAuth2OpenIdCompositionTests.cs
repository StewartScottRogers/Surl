using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Surl.Authentication;
using Surl.Cli;
using Surl.HttpServing;
using Surl.Jose;
using Surl.OpenIdProvider;
using Surl.Output;
using Surl.Protocol.Abstractions;
using OpenIdProviderHost = Surl.OpenIdProvider.OpenIdProvider;

namespace Surl.Composition;

/// <summary>
/// The OpenID Connect options composed into the instance's one provider, over the account book: the JWKS publishes the key
/// <c>--oauth2-signing-key</c> names, a <c>--oauth2-user</c> login gets a code from <c>/oauth2/authorize</c> that the token
/// endpoint redeems, and the start warnings and refusals (ADR-0211 decisions 4 and 8, BL-2637).
/// </summary>
[TestClass]
public sealed class OAuth2OpenIdCompositionTests
{
    private const string Origin = "https://127.0.0.1:8443";
    private const string RedirectUri = "https://app.example/cb";
    private const string Challenge = "E9Melhoa2OwvFrEMTJguCHaoeK1t8URWbuGJSstw-cM";
    private const string Verifier = "dBjftJeZ4CVP-mB92K27uhbUJU1p1r_wW1gFWFOEjXk";
    private const string BasicAlice = "Basic YWxpY2U6cHc=";

    [TestMethod]
    public void ReadStartInputs_NoKeyAndNoUsers_ReadsNothing()
    {
        var (key, exitCode, message) = OAuth2Composition.ReadStartInputs(new SurlCommandLine(), _ => throw new IOException(), ["alice"]);

        Assert.IsNull(key);
        Assert.AreEqual(SurlExitCode.Ok, exitCode);
        Assert.IsNull(message);
    }

    [TestMethod]
    public void ReadStartInputs_AUserNamingNoAccount_IsRefusedAsFailedInit()
    {
        var commandLine = new SurlCommandLine { OAuth2Users = [new("ghost", new Dictionary<string, string>())] };

        var (_, exitCode, message) = OAuth2Composition.ReadStartInputs(commandLine, _ => [], ["alice"]);

        Assert.AreEqual(SurlExitCode.FailedInit, exitCode);
        Assert.AreEqual("(2) --oauth2-user: there is no account named ghost", message);
    }

    [TestMethod]
    public void ReadStartInputs_AKeyFileAndAKnownUser_GivesTheKey()
    {
        using var ecdsa = ECDsa.Create(ECCurve.NamedCurves.nistP256);
        var pem = ecdsa.ExportPkcs8PrivateKeyPem();
        var commandLine = new SurlCommandLine { OAuth2SigningKeyFile = "key.pem", OAuth2Users = [new("alice", new Dictionary<string, string>())] };

        var (key, exitCode, message) = OAuth2Composition.ReadStartInputs(commandLine, _ => Encoding.UTF8.GetBytes(pem), ["alice"]);

        Assert.AreEqual("ES256", key!.PublicKey.Algorithm);
        Assert.AreEqual(SurlExitCode.Ok, exitCode);
        Assert.IsNull(message);
    }

    [TestMethod]
    public void ReadStartInputs_AnUnreadableKeyFile_IsCouldNotReadFileNamingTheFile()
    {
        var commandLine = new SurlCommandLine { OAuth2SigningKeyFile = "key.pem" };

        var (key, exitCode, message) = OAuth2Composition.ReadStartInputs(commandLine, _ => throw new IOException("gone"), []);

        Assert.IsNull(key);
        Assert.AreEqual(SurlExitCode.CouldNotReadFile, exitCode);
        Assert.AreEqual("(37) Could not read OAuth 2.0 signing key file key.pem", message);
    }

    [TestMethod]
    public void ReadStartInputs_AKeyFileThatIsNoPrivateKey_IsACertificateProblemNamingTheFileNotTheText()
    {
        var commandLine = new SurlCommandLine { OAuth2SigningKeyFile = "key.pem" };

        var (key, exitCode, message) = OAuth2Composition.ReadStartInputs(commandLine, _ => "TOP-SECRET-TEXT"u8.ToArray(), []);

        Assert.IsNull(key);
        Assert.AreEqual(SurlExitCode.CertificateProblem, exitCode);
        StringAssert.StartsWith(message, "(58) OAuth 2.0 signing key file key.pem: ");
        Assert.DoesNotContain("TOP-SECRET", message);
    }

    [TestMethod]
    public void Compose_APublicClientAlone_GivesAProviderThatClaimsTheOpenIdPaths()
    {
        var provider = OAuth2Composition.Compose(new SurlCommandLine { OAuth2PublicClients = ["pub"] }, TimeProvider.System, null, Book());

        Assert.IsTrue(provider!.Claims("/oauth2/token"));
        Assert.IsTrue(provider.Claims("/oauth2/authorize"));
        Assert.IsTrue(provider.Claims("/oauth2/jwks"));
        Assert.IsTrue(provider.Claims("/.well-known/openid-configuration"));
    }

    [TestMethod]
    public void Compose_OnlyAClientCredentialsClient_DoesNotClaimTheAuthorizePath()
    {
        var provider = OAuth2Composition.Compose(
            new SurlCommandLine { OAuth2Clients = [new("app", "s3cret")] }, TimeProvider.System, null, Book());

        Assert.IsFalse(provider!.Claims("/oauth2/authorize"));
    }

    [TestMethod]
    public async Task Jwks_WithASigningKeyFile_PublishesThatKeysPublicHalfAndSignsWithIt()
    {
        using var rsa = RSA.Create(2048);
        var key = OAuth2SigningKeyReader.TryRead(rsa.ExportPkcs8PrivateKeyPem(), out _)!;
        var provider = ComposeFlow(signingKey: key);

        var jwks = JsonDocument.Parse(BodyText(await GetAsync(provider, "/oauth2/jwks"))).RootElement.GetProperty("keys")[0];
        var idToken = await RedeemIdTokenAsync(provider);

        Assert.AreEqual("RS256", jwks.GetProperty("alg").GetString());
        Assert.AreEqual(key.PublicKey.KeyId, jwks.GetProperty("kid").GetString());
        Assert.AreEqual(Base64Url.Encode(rsa.ExportParameters(false).Modulus!), jwks.GetProperty("n").GetString());
        Assert.IsFalse(jwks.TryGetProperty("d", out _));
        Assert.IsTrue(Jws.Verify(idToken, key.PublicKey).IsValid);
    }

    [TestMethod]
    public async Task AuthorizeThenToken_AUserLoginGetsACodeThatTheTokenEndpointRedeems()
    {
        var provider = ComposeFlow();

        var authorized = await AuthorizeAsync(provider, BasicAlice);
        var code = Parameters(authorized)["code"];
        var redeemed = await RedeemAsync(provider, code);

        Assert.AreEqual(302, authorized.Status.Code);
        Assert.AreEqual("xyz", Parameters(authorized)["state"]);
        Assert.AreEqual(200, redeemed.Status.Code);
        var body = JsonDocument.Parse(BodyText(redeemed)).RootElement;
        Assert.AreEqual("Bearer", body.GetProperty("token_type").GetString());
        Assert.IsTrue(body.TryGetProperty("refresh_token", out _));
        var jwks = JsonWebKey.TryParse(JsonDocument.Parse(BodyText(await GetAsync(provider, "/oauth2/jwks"))).RootElement.GetProperty("keys")[0].GetRawText(), out var jwk);
        Assert.IsTrue(jwks);
        var idToken = body.GetProperty("id_token").GetString()!;
        Assert.IsTrue(Jws.Verify(idToken, jwk!).IsValid);
        var claims = JsonDocument.Parse(Verified(idToken, jwk!)).RootElement;
        Assert.AreEqual("alice", claims.GetProperty("sub").GetString());
        Assert.AreEqual("Alice Example", claims.GetProperty("name").GetString());
        Assert.AreEqual("pub", claims.GetProperty("aud").GetString());
        Assert.AreEqual(Origin, claims.GetProperty("iss").GetString());
    }

    [TestMethod]
    public async Task Authorize_AWrongPasswordAnAccountThatIsNoOpenIdUserOrNoLogin_IsRefused()
    {
        var provider = ComposeFlow();

        var wrongPassword = await AuthorizeAsync(provider, "Basic YWxpY2U6bm9wZQ==");
        var notAUser = await AuthorizeAsync(provider, "Basic Ym9iOnB3");
        var noLogin = await AuthorizeAsync(provider, null);

        Assert.AreEqual("access_denied", Parameters(wrongPassword)["error"]);
        Assert.AreEqual("access_denied", Parameters(notAUser)["error"]);
        Assert.AreEqual(401, noLogin.Status.Code);
    }

    [TestMethod]
    public async Task Authorize_APasswordChangedWhileRunning_IsJudgedAtOnce()
    {
        var accounts = Book();
        var provider = ComposeFlow(accounts: accounts);

        accounts.SetPassword("alice", "changed");
        var answer = await AuthorizeAsync(provider, BasicAlice);

        Assert.AreEqual("access_denied", Parameters(answer)["error"]);
    }

    [TestMethod]
    public async Task Authorize_AnUnregisteredRedirectUri_IsBadRequest()
    {
        var provider = ComposeFlow();

        var answer = await GetAsync(
            provider,
            "/oauth2/authorize?response_type=code&client_id=pub&redirect_uri=" + Uri.EscapeDataString("https://evil.example/cb") + "&code_challenge=" + Challenge + "&code_challenge_method=S256",
            BasicAlice);

        Assert.AreEqual(400, answer.Status.Code);
    }

    [TestMethod]
    public async Task Token_ByDefault_IsOpaqueAndWithTheJwtFormatIsASignedJwtTheProviderAccepts()
    {
        var opaque = ComposeFlow();
        var jwt = ComposeFlow(tokenFormat: OAuth2TokenFormat.Jwt);

        var opaqueToken = AccessTokenOf(await RedeemAsync(opaque, await CodeOfAsync(opaque)));
        var jwtToken = AccessTokenOf(await RedeemAsync(jwt, await CodeOfAsync(jwt)));

        Assert.AreEqual(43, opaqueToken.Length);
        Assert.AreEqual(2, jwtToken.Count(character => character == '.'));
        Assert.IsTrue(opaque.TryAcceptToken(Encoding.ASCII.GetBytes(opaqueToken), out var principal));
        Assert.AreEqual("alice", principal!.Name);
        Assert.IsTrue(jwt.TryAcceptToken(Encoding.ASCII.GetBytes(jwtToken), out _));
    }

    [TestMethod]
    public async Task Token_ARefreshTokenIsRedeemedForANewAccessToken()
    {
        var provider = ComposeFlow(refreshLifetime: 120);
        var redeemed = JsonDocument.Parse(BodyText(await RedeemAsync(provider, await CodeOfAsync(provider)))).RootElement;

        var refreshed = await PostTokenAsync(provider, "grant_type=refresh_token&client_id=pub&refresh_token=" + redeemed.GetProperty("refresh_token").GetString());

        Assert.AreEqual(200, refreshed.Status.Code);
        StringAssert.Contains(BodyText(refreshed), "access_token");
    }

    [TestMethod]
    public async Task Discovery_UsesTheIssuerGivenAndNamesThePlainMethodOnlyWhenAllowed()
    {
        var strict = ComposeFlow(issuer: "https://idp.example/tenant");
        var loose = ComposeFlow(allowPlainPkce: true);

        var strictDocument = JsonDocument.Parse(BodyText(await GetAsync(strict, "/.well-known/openid-configuration"))).RootElement;
        var looseDocument = JsonDocument.Parse(BodyText(await GetAsync(loose, "/.well-known/openid-configuration"))).RootElement;

        Assert.AreEqual("https://idp.example/tenant", strictDocument.GetProperty("issuer").GetString());
        Assert.AreEqual(1, strictDocument.GetProperty("code_challenge_methods_supported").GetArrayLength());
        Assert.AreEqual(2, looseDocument.GetProperty("code_challenge_methods_supported").GetArrayLength());
    }

    [TestMethod]
    public async Task Seed_TwoStartsWithTheSameSeedGiveTheSameKeyAndCodeAndAnotherSeedDoesNot()
    {
        var first = ComposeFlow(seed: 7);
        var second = ComposeFlow(seed: 7);
        var other = ComposeFlow(seed: 8);

        var firstKey = BodyText(await GetAsync(first, "/oauth2/jwks"));

        Assert.AreEqual(firstKey, BodyText(await GetAsync(second, "/oauth2/jwks")));
        Assert.AreNotEqual(firstKey, BodyText(await GetAsync(other, "/oauth2/jwks")));
        Assert.AreEqual(await CodeOfAsync(first), await CodeOfAsync(second));
        Assert.AreNotEqual(await CodeOfAsync(first), await CodeOfAsync(other));
    }

    [TestMethod]
    public void WriteLooseningWarnings_PlainPkceAndSeed_WriteOneLineEach()
    {
        using var log = new StringWriter();

        OAuth2Composition.WriteLooseningWarnings(
            new SurlCommandLine { LogLevel = LogLevel.Info, OAuth2PublicClients = ["pub"], OAuth2AllowPlainPkce = true, OAuth2Seed = 99 }, log);

        var lines = log.ToString().Split('\n', StringSplitOptions.RemoveEmptyEntries);
        Assert.HasCount(2, lines);
        StringAssert.StartsWith(lines[0], "surl: warning: --oauth2-allow-plain-pkce:");
        Assert.AreEqual("surl: warning: --oauth2-seed makes every OAuth 2.0 token and key predictable", lines[1].TrimEnd());
        Assert.DoesNotContain("99", log.ToString());
    }

    [TestMethod]
    public void WriteLooseningWarnings_QuietLevelOrNoProvider_WriteNothingForTheNewOptions()
    {
        using var log = new StringWriter();

        OAuth2Composition.WriteLooseningWarnings(
            new SurlCommandLine { LogLevel = LogLevel.None, OAuth2PublicClients = ["pub"], OAuth2Seed = 1 }, log);
        OAuth2Composition.WriteLooseningWarnings(new SurlCommandLine { LogLevel = LogLevel.Info, OAuth2Seed = 1 }, log);

        Assert.AreEqual(string.Empty, log.ToString());
    }

    private static AccountBook Book() => new([new Account("alice", "pw"), new Account("bob", "pw")]);

    private static OpenIdProviderHost ComposeFlow(
        OAuth2SigningKey? signingKey = null,
        AccountBook? accounts = null,
        OAuth2TokenFormat tokenFormat = OAuth2TokenFormat.Opaque,
        int? refreshLifetime = null,
        string? issuer = null,
        bool allowPlainPkce = false,
        long? seed = null) =>
        OAuth2Composition.Compose(
            new SurlCommandLine
            {
                OAuth2Clients = [new("app", "s3cret")],
                OAuth2PublicClients = ["pub"],
                OAuth2RedirectUris = [new("pub", RedirectUri)],
                OAuth2Users = [new("alice", new Dictionary<string, string> { ["name"] = "Alice Example" })],
                OAuth2TokenFormat = tokenFormat,
                OAuth2RefreshLifetimeSeconds = refreshLifetime,
                OAuth2Issuer = issuer,
                OAuth2AllowPlainPkce = allowPlainPkce,
                OAuth2Seed = seed,
            },
            TimeProvider.System,
            signingKey,
            accounts ?? Book())!;

    private static Task<HttpAnswer> AuthorizeAsync(OpenIdProviderHost provider, string? authorization) =>
        GetAsync(
            provider,
            "/oauth2/authorize?response_type=code&client_id=pub&redirect_uri=" + Uri.EscapeDataString(RedirectUri)
            + "&code_challenge=" + Challenge + "&code_challenge_method=S256&state=xyz&scope=openid%20profile",
            authorization);

    private static async Task<string> CodeOfAsync(OpenIdProviderHost provider) =>
        Parameters(await AuthorizeAsync(provider, BasicAlice))["code"];

    private static Task<HttpAnswer> RedeemAsync(OpenIdProviderHost provider, string code) =>
        PostTokenAsync(
            provider,
            $"grant_type=authorization_code&code={code}&redirect_uri={Uri.EscapeDataString(RedirectUri)}&code_verifier={Verifier}&client_id=pub");

    private static async Task<string> RedeemIdTokenAsync(OpenIdProviderHost provider) =>
        JsonDocument.Parse(BodyText(await RedeemAsync(provider, await CodeOfAsync(provider)))).RootElement.GetProperty("id_token").GetString()!;

    private static string AccessTokenOf(HttpAnswer answer) =>
        JsonDocument.Parse(BodyText(answer)).RootElement.GetProperty("access_token").GetString()!;

    private static Task<HttpAnswer> GetAsync(OpenIdProviderHost provider, string target, string? authorization = null) =>
        provider.AnswerAsync(
            new HttpRequest("GET", target, null, authorization is null ? [] : [new("Authorization", authorization)], new OAuth2FakeRequestBody(string.Empty)),
            CancellationToken.None,
            Origin);

    private static Task<HttpAnswer> PostTokenAsync(OpenIdProviderHost provider, string body) =>
        provider.AnswerAsync(
            new HttpRequest("POST", "/oauth2/token", null, [new("Content-Type", "application/x-www-form-urlencoded")], new OAuth2FakeRequestBody(body)),
            CancellationToken.None,
            Origin);

    private static Dictionary<string, string> Parameters(HttpAnswer answer)
    {
        var location = answer.Fields.First(field => field.Key == "Location").Value;

        return location[(location.IndexOf('?', StringComparison.Ordinal) + 1)..]
            .Split('&')
            .Select(pair => pair.Split('=', 2))
            .ToDictionary(pair => pair[0], pair => Uri.UnescapeDataString(pair[1]));
    }

    private static string BodyText(HttpAnswer answer) => Encoding.UTF8.GetString(((HttpAnswerBody.Bytes)answer.Body).Content.Span);

    private static string Verified(string token, JsonWebKey key) => Encoding.UTF8.GetString(Jws.Verify(token, key).Payload);
}
