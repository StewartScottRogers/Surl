using System.Text;

namespace Surl.Api;

// BL-2638: the OpenID Connect members are spellings of BL-2637's options (ADR-0211 decision 7).
public sealed partial class SurlServerArgumentsTests
{
    private static SurlServerOptions OpenIdOptions()
    {
        var options = ApiTestSeams.Options(HttpListenUrl);
        options.OAuth2Clients.Add(new SurlOAuth2Client("app", "s3cret"));
        options.OAuth2AllowPlainHttp = true;
        return options;
    }

    [TestMethod]
    public void Parse_OpenIdConnectMembers_ComposeWhatTheOptionsCompose()
    {
        var options = OpenIdOptions();
        options.OAuth2PublicClients.Add("pub");
        options.OAuth2RedirectUris.Add(new SurlOAuth2RedirectUri("pub", "https://app.example/cb?x=1"));
        options.OAuth2Users.Add(new SurlOAuth2User("alice", new Dictionary<string, string> { ["name"] = "Alice Example", ["locale"] = "en" }));
        options.OAuth2Users.Add(new SurlOAuth2User("bob"));
        options.OAuth2SigningKey = "-----BEGIN PRIVATE KEY-----";
        options.OAuth2Issuer = "https://idp.example/tenant";
        options.OAuth2TokenFormat = SurlOAuth2TokenFormat.Jwt;
        options.OAuth2RefreshLifetime = TimeSpan.FromMinutes(2);
        options.OAuth2AllowPlainPkce = true;
        options.OAuth2Seed = -7;

        var actual = AssertComposesAsSurl(
            options, HttpListenUrl, "--oauth2-client", "app:s3cret", "--oauth2-allow-http", "--oauth2-public-client", "pub",
            "--oauth2-redirect-uri", "pub=https://app.example/cb?x=1", "--oauth2-user", "alice;name=Alice Example;locale=en",
            "--oauth2-user", "bob", "--oauth2-signing-key", OAuth2OpenIdArguments.SigningKeyPath,
            "--oauth2-issuer", "https://idp.example/tenant", "--oauth2-token-format", "jwt", "--oauth2-refresh-lifetime", "120",
            "--oauth2-allow-plain-pkce", "--oauth2-seed", "-7");

        CollectionAssert.AreEqual(new[] { "pub" }, actual.OAuth2PublicClients.ToArray());
        Assert.AreEqual("pub", actual.OAuth2RedirectUris[0].ClientId);
        Assert.AreEqual("Alice Example", actual.OAuth2Users[0].Claims["name"]);
        Assert.AreEqual(OAuth2OpenIdArguments.SigningKeyPath, actual.OAuth2SigningKeyFile);
        Assert.AreEqual(Surl.Cli.OAuth2TokenFormat.Jwt, actual.OAuth2TokenFormat);
        Assert.AreEqual(120, actual.OAuth2RefreshLifetimeSeconds);
        Assert.IsTrue(actual.OAuth2AllowPlainPkce);
        Assert.AreEqual(-7L, actual.OAuth2Seed);
    }

    [TestMethod]
    public void Parse_AnOpaqueTokenFormat_ComposesTheOpaqueWord()
    {
        var options = OpenIdOptions();
        options.OAuth2TokenFormat = SurlOAuth2TokenFormat.Opaque;
        options.OAuth2Issuer = null;

        var actual = AssertComposesAsSurl(options, HttpListenUrl, "--oauth2-client", "app:s3cret", "--oauth2-allow-http", "--oauth2-token-format", "opaque");

        Assert.AreEqual(Surl.Cli.OAuth2TokenFormat.Opaque, actual.OAuth2TokenFormat);
    }

    [TestMethod]
    public void Compose_NoOpenIdConnectMember_AddsNoOpenIdConnectWord()
    {
        var arguments = SurlServerArguments.Compose(OpenIdOptions());

        CollectionAssert.AreEqual(
            new[] { "--oauth2-client", "app:s3cret", "--oauth2-allow-http" }, arguments.SkipWhile(argument => argument != "--oauth2-client").ToArray());
    }

    [TestMethod]
    public void ThrowIfMisused_ANullItemOrAColonOrEqualsSignInAnId_IsAnArgumentException()
    {
        var misused = new Action<SurlServerOptions>[]
        {
            options => options.OAuth2PublicClients.Add(null!),
            options => options.OAuth2PublicClients.Add("a:b"),
            options => options.OAuth2RedirectUris.Add(null!),
            options => options.OAuth2RedirectUris.Add(new SurlOAuth2RedirectUri(null!, "https://x.example/")),
            options => options.OAuth2RedirectUris.Add(new SurlOAuth2RedirectUri("a", null!)),
            options => options.OAuth2RedirectUris.Add(new SurlOAuth2RedirectUri("a=b", "https://x.example/")),
            options => options.OAuth2Users.Add(null!),
            options => options.OAuth2Users.Add(new SurlOAuth2User(null!)),
            options => options.OAuth2Users.Add(new SurlOAuth2User(string.Empty)),
            options => options.OAuth2Users.Add(new SurlOAuth2User("a;b")),
            options => options.OAuth2Users.Add(new SurlOAuth2User("a", new Dictionary<string, string> { ["name"] = null! })),
            options => options.OAuth2Users.Add(new SurlOAuth2User("a", new Dictionary<string, string> { ["na=me"] = "x" })),
            options => options.OAuth2Users.Add(new SurlOAuth2User("a", new Dictionary<string, string> { ["na;me"] = "x" })),
            options => options.OAuth2Users.Add(new SurlOAuth2User("a", new Dictionary<string, string> { ["name"] = "TOP;SECRET" })),
            options => options.OAuth2SigningKey = "  ",
            options => options.OAuth2RefreshLifetime = TimeSpan.FromMilliseconds(1500),
        };

        foreach (var misuse in misused)
        {
            var options = OpenIdOptions();
            misuse(options);

            var exception = Assert.ThrowsExactly<ArgumentException>(() => SurlServerArguments.ThrowIfMisused(options));

            Assert.DoesNotContain("TOP;SECRET", exception.Message);
        }
    }

    [TestMethod]
    public void ThrowIfMisused_AWellFormedOpenIdConnectSet_IsAccepted()
    {
        var options = OpenIdOptions();
        options.OAuth2PublicClients.Add("pub");
        options.OAuth2RedirectUris.Add(new SurlOAuth2RedirectUri("pub", "https://x.example/"));
        options.OAuth2Users.Add(new SurlOAuth2User("a", new Dictionary<string, string> { ["name"] = "A" }));
        options.OAuth2SigningKey = "pem";
        options.OAuth2RefreshLifetime = TimeSpan.FromSeconds(5);

        SurlServerArguments.ThrowIfMisused(options);

        Assert.AreEqual("pub", options.OAuth2PublicClients[0]);
    }

    [TestMethod]
    public void ReadStartFileWithSigningKey_WithoutAKey_ReturnsTheHostsReaderUntouched()
    {
        Func<string, byte[]> reader = _ => [];

        Assert.AreSame(reader, OAuth2OpenIdArguments.ReadStartFileWithSigningKey(new SurlServerOptions(), reader));
        Assert.IsNull(OAuth2OpenIdArguments.ReadStartFileWithSigningKey(new SurlServerOptions(), null));
    }

    [TestMethod]
    public void ReadStartFileWithSigningKey_WithAKey_AnswersItsPathFromMemoryAndTheRestFromTheHostOrTheDisk()
    {
        var options = new SurlServerOptions { OAuth2SigningKey = "PEM-TEXT" };
        var viaHost = OAuth2OpenIdArguments.ReadStartFileWithSigningKey(options, path => Encoding.UTF8.GetBytes("host:" + path))!;
        var viaDisk = OAuth2OpenIdArguments.ReadStartFileWithSigningKey(options, null)!;

        Assert.AreEqual("PEM-TEXT", Encoding.UTF8.GetString(viaHost(OAuth2OpenIdArguments.SigningKeyPath)));
        Assert.AreEqual("host:other.txt", Encoding.UTF8.GetString(viaHost("other.txt")));
        Assert.AreEqual("PEM-TEXT", Encoding.UTF8.GetString(viaDisk(OAuth2OpenIdArguments.SigningKeyPath)));
        Assert.Throws<FileNotFoundException>(() => viaDisk("surl-no-such-file-for-bl-2638.txt"));
    }
}
