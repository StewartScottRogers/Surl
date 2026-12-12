using Surl.Cli;
using Surl.Output;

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
}
