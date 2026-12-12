namespace Surl.Api;

// BL-2629: the OAuth 2.0 token endpoint members are spellings of --oauth2-client, --oauth2-token-path,
// --oauth2-token-lifetime and --oauth2-allow-http (ADR-0211 decision 7).
public sealed partial class SurlServerArgumentsTests
{
    [TestMethod]
    public void Parse_OAuth2Members_ComposeWhatTheFourOptionsCompose()
    {
        var options = ApiTestSeams.Options(HttpListenUrl);
        options.OAuth2Clients.Add(new SurlOAuth2Client("app", "s:3cret"));
        options.OAuth2Clients.Add(new SurlOAuth2Client("other", "x"));
        options.OAuth2TokenPath = "/t";
        options.OAuth2TokenLifetime = TimeSpan.FromMinutes(2);
        options.OAuth2AllowPlainHttp = true;

        var actual = AssertComposesAsSurl(
            options, HttpListenUrl, "--oauth2-client", "app:s:3cret", "--oauth2-client", "other:x",
            "--oauth2-token-path", "/t", "--oauth2-token-lifetime", "120", "--oauth2-allow-http");

        Assert.HasCount(2, actual.OAuth2Clients);
        Assert.AreEqual(120, actual.OAuth2TokenLifetimeSeconds);
        Assert.IsTrue(actual.OAuth2AllowHttp);
    }

    [TestMethod]
    public void Compose_NoOAuth2Member_AddsNoOAuth2Word()
    {
        var arguments = SurlServerArguments.Compose(ApiTestSeams.Options(HttpListenUrl));

        Assert.IsFalse(arguments.Any(argument => argument.StartsWith("--oauth2", StringComparison.Ordinal)));
    }

    [TestMethod]
    public void ThrowIfMisused_ANullOAuth2Client_IsAnArgumentException()
    {
        var options = ApiTestSeams.Options(HttpListenUrl);
        options.OAuth2Clients.Add(null!);

        Assert.ThrowsExactly<ArgumentException>(() => SurlServerArguments.ThrowIfMisused(options));
    }

    [TestMethod]
    public void ThrowIfMisused_AnOAuth2ClientWithANullIdOrSecretOrAColonInTheId_IsAnArgumentExceptionNamingNoSecret()
    {
        foreach (var client in new[] { new SurlOAuth2Client(null!, "s"), new SurlOAuth2Client("a", null!), new SurlOAuth2Client("a:b", "hunter2") })
        {
            var options = ApiTestSeams.Options(HttpListenUrl);
            options.OAuth2Clients.Add(client);

            var exception = Assert.ThrowsExactly<ArgumentException>(() => SurlServerArguments.ThrowIfMisused(options));

            Assert.DoesNotContain("hunter2", exception.Message);
        }
    }

    [TestMethod]
    public void ThrowIfMisused_AnOAuth2TokenLifetimeWithAFractionOfASecond_IsAnArgumentException()
    {
        var options = ApiTestSeams.Options(HttpListenUrl);
        options.OAuth2TokenLifetime = TimeSpan.FromMilliseconds(1500);

        Assert.ThrowsExactly<ArgumentException>(() => SurlServerArguments.ThrowIfMisused(options));
    }

    [TestMethod]
    public void ThrowIfMisused_AWholeSecondOAuth2TokenLifetime_IsAccepted()
    {
        var options = ApiTestSeams.Options(HttpListenUrl);
        options.OAuth2TokenLifetime = TimeSpan.FromSeconds(5);

        SurlServerArguments.ThrowIfMisused(options);

        Assert.AreEqual(TimeSpan.FromSeconds(5), options.OAuth2TokenLifetime);
    }

    [TestMethod]
    public void ToString_AnOAuth2Client_NamesTheIdAndNotTheSecret()
    {
        var client = new SurlOAuth2Client("app", "s3cret");

        Assert.AreEqual("SurlOAuth2Client { Id = app }", client.ToString());
    }
}
