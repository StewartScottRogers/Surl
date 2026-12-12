using System.Text;
using System.Text.Json;
using Surl.Cli;
using Surl.HttpServing;
using Surl.Output;
using OpenIdProviderHost = Surl.OpenIdProvider.OpenIdProvider;

namespace Surl.Composition;

/// <summary>
/// <c>--oauth2-client</c> and its options composed into the instance's one OpenID provider and the start warning
/// (ADR-0211 decision 3, BL-2627).
/// </summary>
[TestClass]
public sealed class OAuth2CompositionTests
{
    [TestMethod]
    public void Compose_WithoutAClient_GivesNoProvider() =>
        Assert.IsNull(OAuth2Composition.Compose(new SurlCommandLine(), TimeProvider.System, null, new Surl.Authentication.AccountBook([])));

    [TestMethod]
    public void Compose_WithAClient_ClaimsTheDefaultTokenPathOnly()
    {
        var provider = OAuth2Composition.Compose(new SurlCommandLine { OAuth2Clients = [new("app", "s3cret")] }, TimeProvider.System, null, new Surl.Authentication.AccountBook([]));

        Assert.IsTrue(provider!.Claims("/oauth2/token"));
        Assert.IsFalse(provider.Claims("/other"));
    }

    [TestMethod]
    public void Compose_WithATokenPath_ClaimsThatPath()
    {
        var commandLine = new SurlCommandLine { OAuth2Clients = [new("app", "s3cret")], OAuth2TokenPath = "/t/x" };

        var provider = OAuth2Composition.Compose(commandLine, TimeProvider.System, null, new Surl.Authentication.AccountBook([]));

        Assert.IsTrue(provider!.Claims("/t/x"));
        Assert.IsFalse(provider.Claims("/oauth2/token"));
    }

    [TestMethod]
    public void Compose_AClientAndAnOpenIdConnectOption_ClaimsTheDevicePathAndHoldsDevices()
    {
        var provider = ComposeDevice(new ManualTimeProvider(), seed: null);

        Assert.IsTrue(provider.Claims("/oauth2/device"));
        Assert.IsNotNull(provider.Devices);
    }

    [TestMethod]
    public void Compose_OnlyAClientCredentialsClient_DoesNotClaimTheDevicePathAndHoldsNoDevices()
    {
        var provider = OAuth2Composition.Compose(
            new SurlCommandLine { OAuth2Clients = [new("app", "s3cret")] }, TimeProvider.System, null, new Surl.Authentication.AccountBook([]));

        Assert.IsFalse(provider!.Claims("/oauth2/device"));
        Assert.IsNull(provider.Devices);
    }

    [TestMethod]
    public async Task DeviceFlow_AuthorizationPendingThenApprovedThenTokens_RunsThroughTheComposedProvider()
    {
        var clock = new ManualTimeProvider();
        var provider = ComposeDevice(clock, seed: null);

        var issued = JsonDocument.Parse(BodyText(await PostAsync(provider, "/oauth2/device", "client_id=pub&scope=openid"))).RootElement;
        var deviceCode = issued.GetProperty("device_code").GetString()!;
        var pending = await PostAsync(provider, "/oauth2/token", PollBody(deviceCode));
        provider.Devices!.Decide(issued.GetProperty("user_code").GetString()!, approve: true, subject: null);
        clock.Advance(TimeSpan.FromSeconds(6));
        var approved = await PostAsync(provider, "/oauth2/token", PollBody(deviceCode));

        Assert.AreEqual(400, pending.Status.Code);
        StringAssert.Contains(BodyText(pending), "authorization_pending");
        Assert.AreEqual(200, approved.Status.Code);
        var tokens = JsonDocument.Parse(BodyText(approved)).RootElement;
        Assert.IsTrue(tokens.TryGetProperty("access_token", out _));
        Assert.IsTrue(tokens.TryGetProperty("id_token", out _));
    }

    [TestMethod]
    public async Task DeviceFlow_TheSameSeedOnTwoInstances_GivesTheSameUserCode()
    {
        var first = ComposeDevice(new ManualTimeProvider(), seed: 11);
        var second = ComposeDevice(new ManualTimeProvider(), seed: 11);
        var other = ComposeDevice(new ManualTimeProvider(), seed: 12);

        var firstCode = await UserCodeAsync(first);

        Assert.AreEqual(firstCode, await UserCodeAsync(second));
        Assert.AreNotEqual(firstCode, await UserCodeAsync(other));
    }

    [TestMethod]
    public void TryAcceptToken_ATokenNobodyIssued_IsRefused()
    {
        var provider = OAuth2Composition.Compose(new SurlCommandLine { OAuth2Clients = [new("app", "s3cret")] }, TimeProvider.System, null, new Surl.Authentication.AccountBook([]));

        Assert.IsFalse(provider!.TryAcceptToken("nope"u8, out var principal));
        Assert.IsNull(principal);
    }

    [TestMethod]
    public void WriteLooseningWarnings_AllowHttpWithAClient_WritesOneLine()
    {
        using var log = new StringWriter();

        OAuth2Composition.WriteLooseningWarnings(
            new SurlCommandLine { LogLevel = LogLevel.Info, OAuth2Clients = [new("app", "s3cret")], OAuth2AllowHttp = true }, log);

        StringAssert.StartsWith(log.ToString(), "surl: warning: --oauth2-allow-http:");
        Assert.DoesNotContain("s3cret", log.ToString());
    }

    [TestMethod]
    public void WriteLooseningWarnings_QuietLevelNoClientOrNoAllowHttp_WritesNothing()
    {
        using var log = new StringWriter();
        var client = new OAuth2ClientCredential("app", "s3cret");

        OAuth2Composition.WriteLooseningWarnings(new SurlCommandLine { LogLevel = LogLevel.None, OAuth2Clients = [client], OAuth2AllowHttp = true }, log);
        OAuth2Composition.WriteLooseningWarnings(new SurlCommandLine { LogLevel = LogLevel.Info, OAuth2AllowHttp = true }, log);
        OAuth2Composition.WriteLooseningWarnings(new SurlCommandLine { LogLevel = LogLevel.Info, OAuth2Clients = [client] }, log);

        Assert.AreEqual(string.Empty, log.ToString());
    }

    private static OpenIdProviderHost ComposeDevice(TimeProvider clock, long? seed) =>
        OAuth2Composition.Compose(
            new SurlCommandLine { OAuth2PublicClients = ["pub"], OAuth2Seed = seed },
            clock,
            null,
            new Surl.Authentication.AccountBook([]))!;

    private static string PollBody(string deviceCode) =>
        $"grant_type={Uri.EscapeDataString("urn:ietf:params:oauth:grant-type:device_code")}&device_code={deviceCode}&client_id=pub";

    private static async Task<string> UserCodeAsync(OpenIdProviderHost provider) =>
        JsonDocument.Parse(BodyText(await PostAsync(provider, "/oauth2/device", "client_id=pub"))).RootElement.GetProperty("user_code").GetString()!;

    private static Task<HttpAnswer> PostAsync(OpenIdProviderHost provider, string target, string body) =>
        provider.AnswerAsync(
            new HttpRequest("POST", target, null, [new("Content-Type", "application/x-www-form-urlencoded")], new OAuth2FakeRequestBody(body)),
            CancellationToken.None,
            "https://127.0.0.1:8443");

    private static string BodyText(HttpAnswer answer) => Encoding.UTF8.GetString(((HttpAnswerBody.Bytes)answer.Body).Content.Span);
}
