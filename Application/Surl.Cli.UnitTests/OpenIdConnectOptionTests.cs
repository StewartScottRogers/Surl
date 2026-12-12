using Surl.Protocol.Abstractions;

namespace Surl.Cli;

/// <summary>
/// <c>--oauth2-public-client</c>, <c>--oauth2-redirect-uri</c>, <c>--oauth2-user</c>, <c>--oauth2-signing-key</c>,
/// <c>--oauth2-issuer</c>, <c>--oauth2-token-format</c>, <c>--oauth2-refresh-lifetime</c>, <c>--oauth2-allow-plain-pkce</c>
/// and <c>--oauth2-seed</c> read into <see cref="SurlCommandLine"/>, and their refusals (ADR-0211 decisions 4 and 8, BL-2637).
/// </summary>
[TestClass]
public sealed class OpenIdConnectOptionTests
{
    private const string SecureUrl = "https://127.0.0.1:8080/";
    private const string PlainUrl = "http://127.0.0.1:8080/";
    private static readonly string[] AppClient = ["--oauth2-client", "app:s3cret"];

    [TestMethod]
    public void Parse_NoOpenIdConnectOption_HasTheDefaults()
    {
        var commandLine = Served(PlainUrl);

        Assert.IsEmpty(commandLine.OAuth2PublicClients);
        Assert.IsEmpty(commandLine.OAuth2RedirectUris);
        Assert.IsEmpty(commandLine.OAuth2Users);
        Assert.IsNull(commandLine.OAuth2SigningKeyFile);
        Assert.IsNull(commandLine.OAuth2Issuer);
        Assert.AreEqual(OAuth2TokenFormat.Opaque, commandLine.OAuth2TokenFormat);
        Assert.IsNull(commandLine.OAuth2RefreshLifetimeSeconds);
        Assert.IsFalse(commandLine.OAuth2AllowPlainPkce);
        Assert.IsNull(commandLine.OAuth2Seed);
    }

    [TestMethod]
    public void Parse_APublicClientAlone_TurnsTheProviderOn()
    {
        var commandLine = Served("--oauth2-public-client", "pub", "--oauth2-public-client=pub2", SecureUrl);

        CollectionAssert.AreEqual(new[] { "pub", "pub2" }, commandLine.OAuth2PublicClients.ToArray());
    }

    [TestMethod]
    [DataRow("")]
    [DataRow("a:b")]
    [DataRow("café")]
    public void Parse_APublicClientIdOutsideTheGrammar_IsRefused(string id) =>
        AssertRefused(["--oauth2-public-client", id, SecureUrl], OAuth2OpenIdOptionReader.BadPublicClientId);

    [TestMethod]
    public void Parse_AnIdGivenAsClientAndAsPublicClient_IsRefusedInEitherOrder()
    {
        AssertRefused(["--oauth2-client", "app:s", "--oauth2-public-client", "app", SecureUrl], OAuth2OptionReader.DuplicateId);
        AssertRefused(["--oauth2-public-client", "app", "--oauth2-client", "app:s", SecureUrl], OAuth2OptionReader.DuplicateId);
        AssertRefused(["--oauth2-public-client", "app", "--oauth2-public-client", "app", SecureUrl], OAuth2OptionReader.DuplicateId);
    }

    [TestMethod]
    public void Parse_TheSixtyFifthClientOfEitherKind_IsRefused()
    {
        var sixtyFour = Enumerable.Range(0, 64).SelectMany(index => new[] { "--oauth2-public-client", $"p{index}" });

        AssertRefused([.. sixtyFour, "--oauth2-public-client", "extra", SecureUrl], OAuth2OptionReader.TooManyClients);
        AssertRefused([.. sixtyFour, "--oauth2-client", "extra:s", SecureUrl], OAuth2OptionReader.TooManyClients);
        Assert.HasCount(64, Served([.. sixtyFour, SecureUrl]).OAuth2PublicClients);
    }

    [TestMethod]
    [DataRow("https://app.example/cb")]
    [DataRow("http://localhost:8080/cb")]
    [DataRow("http://127.0.0.1/cb")]
    [DataRow("http://[::1]:9/cb")]
    [DataRow("com.example.app:/cb", false)]
    public void Parse_ARedirectUri_IsKeptAsWrittenWhenItIsHttpsOrLoopbackHttp(string uri, bool accepted = true)
    {
        string[] arguments = [.. AppClient, "--oauth2-redirect-uri", "app=" + uri, SecureUrl];

        if (accepted)
        {
            Assert.AreEqual(new OAuth2RedirectUri("app", uri), Served(arguments).OAuth2RedirectUris.Single());
        }
        else
        {
            AssertRefused(arguments, OAuth2OpenIdOptionReader.BadRedirectUri);
        }
    }

    [TestMethod]
    [DataRow("http://app.example/cb")]
    [DataRow("https://app.example/cb#frag")]
    [DataRow("https://*.example/cb")]
    [DataRow("/relative")]
    [DataRow("https://app.example/a b")]
    public void Parse_ARedirectUriThatIsUnsafe_IsRefused(string uri) =>
        AssertRefused([.. AppClient, "--oauth2-redirect-uri", "app=" + uri, SecureUrl], OAuth2OpenIdOptionReader.BadRedirectUri);

    [TestMethod]
    public void Parse_ARedirectUriOver512Characters_IsRefused() =>
        AssertRefused([.. AppClient, "--oauth2-redirect-uri", "app=https://a.example/" + new string('x', 512), SecureUrl], OAuth2OpenIdOptionReader.BadRedirectUri);

    [TestMethod]
    public void Parse_ARedirectUriWithNoEqualsOrABadClientId_IsRefused()
    {
        AssertRefused([.. AppClient, "--oauth2-redirect-uri", "https://app.example/cb", SecureUrl], OAuth2OpenIdOptionReader.NeedsIdEqualsUri);
        AssertRefused([.. AppClient, "--oauth2-redirect-uri", "=https://app.example/cb", SecureUrl], OAuth2OptionReader.BadId);
    }

    [TestMethod]
    public void Parse_TheSeventeenthRedirectUriOfOneClient_IsRefusedButAnotherClientMayHaveSixteenToo()
    {
        var sixteen = Enumerable.Range(0, 16).SelectMany(index => new[] { "--oauth2-redirect-uri", $"app=https://a.example/{index}" });

        AssertRefused([.. AppClient, .. sixteen, "--oauth2-redirect-uri", "app=https://a.example/x", SecureUrl], OAuth2OpenIdOptionReader.TooManyRedirectUris);
        Assert.HasCount(16, Served([.. AppClient, .. sixteen, SecureUrl]).OAuth2RedirectUris);
    }

    [TestMethod]
    public void Parse_ARedirectUriNamingNoClient_IsRefusedOnceTheLineIsRead() =>
        AssertRefused([.. AppClient, "--oauth2-redirect-uri", "other=https://a.example/cb", SecureUrl], OAuth2OpenIdOptionReader.RedirectUriNamesNoClient);

    [TestMethod]
    public void Parse_ARedirectUriMayNameAPublicClientGivenAfterIt()
    {
        var commandLine = Served("--oauth2-redirect-uri", "pub=https://a.example/cb", "--oauth2-public-client", "pub", SecureUrl);

        Assert.AreEqual("pub", commandLine.OAuth2RedirectUris.Single().ClientId);
    }

    [TestMethod]
    public void Parse_AUserWithAndWithoutClaims_IsRead()
    {
        var commandLine = Served(
        [
            .. AppClient,
            "--oauth2-user",
            "alice;name=Alice Example;email=a@example.com;email_verified=true;given_name=Alice;family_name=Example;preferred_username=al;locale=en",
            "--oauth2-user",
            "bob",
            SecureUrl,
        ]);

        Assert.AreEqual("alice", commandLine.OAuth2Users[0].Account);
        Assert.AreEqual("Alice Example", commandLine.OAuth2Users[0].Claims["name"]);
        Assert.HasCount(7, commandLine.OAuth2Users[0].Claims);
        Assert.AreEqual("bob", commandLine.OAuth2Users[1].Account);
        Assert.IsEmpty(commandLine.OAuth2Users[1].Claims);
    }

    [TestMethod]
    [DataRow("", "BadUser")]
    [DataRow(";name=x", "BadUser")]
    [DataRow("alice;name", "BadUser")]
    [DataRow("alice;=x", "BadUser")]
    [DataRow("alice;sub=x", "UnknownClaim")]
    [DataRow("alice;nickname=x", "UnknownClaim")]
    [DataRow("alice;email_verified=yes", "BadClaimValue")]
    [DataRow("alice;name=a;name=b", "DuplicateClaim")]
    public void Parse_AUserThatIsBadlyFormed_IsRefused(string argument, string reasonName) =>
        AssertRefused([.. AppClient, "--oauth2-user", argument, SecureUrl], ReasonText(reasonName));

    [TestMethod]
    public void Parse_AUserWithAControlCharacterOrALongClaimValue_IsRefused()
    {
        AssertRefused([.. AppClient, "--oauth2-user", "al\u0001ice", SecureUrl], OAuth2OpenIdOptionReader.BadUser);
        AssertRefused([.. AppClient, "--oauth2-user", "alice;name=" + new string('x', 257), SecureUrl], OAuth2OpenIdOptionReader.BadClaimValue);
        Assert.HasCount(1, Served([.. AppClient, "--oauth2-user", "alice;name=" + new string('x', 256), SecureUrl]).OAuth2Users);
    }

    [TestMethod]
    public void Parse_TheSameUserTwiceOrAnythingPastSixtyFour_IsRefused()
    {
        var sixtyFour = Enumerable.Range(0, 64).SelectMany(index => new[] { "--oauth2-user", $"u{index}" });

        AssertRefused([.. AppClient, "--oauth2-user", "alice", "--oauth2-user", "alice;name=x", SecureUrl], OAuth2OpenIdOptionReader.DuplicateUser);
        AssertRefused([.. AppClient, .. sixtyFour, "--oauth2-user", "extra", SecureUrl], OAuth2OpenIdOptionReader.TooManyUsers);
        Assert.HasCount(64, Served([.. AppClient, .. sixtyFour, SecureUrl]).OAuth2Users);
    }

    [TestMethod]
    public void Parse_ASigningKeyIssuerFormatLifetimeSeedAndPlainPkce_AreRead()
    {
        var commandLine = Served(
        [
            .. AppClient,
            "--oauth2-signing-key", "key.pem",
            "--oauth2-issuer", "https://idp.example/tenant",
            "--oauth2-token-format", "JWT",
            "--oauth2-refresh-lifetime", "120",
            "--oauth2-allow-plain-pkce",
            "--oauth2-seed", "-7",
            SecureUrl,
        ]);

        Assert.AreEqual("key.pem", commandLine.OAuth2SigningKeyFile);
        Assert.AreEqual("https://idp.example/tenant", commandLine.OAuth2Issuer);
        Assert.AreEqual(OAuth2TokenFormat.Jwt, commandLine.OAuth2TokenFormat);
        Assert.AreEqual(120, commandLine.OAuth2RefreshLifetimeSeconds);
        Assert.IsTrue(commandLine.OAuth2AllowPlainPkce);
        Assert.AreEqual(-7L, commandLine.OAuth2Seed);
    }

    [TestMethod]
    public void Parse_TokenFormatOpaqueInAnyCase_IsOpaque() =>
        Assert.AreEqual(OAuth2TokenFormat.Opaque, Served([.. AppClient, "--oauth2-token-format", "OpAque", SecureUrl]).OAuth2TokenFormat);

    [TestMethod]
    public void Parse_AllowPlainPkce_CanBeTurnedOff() =>
        Assert.IsFalse(Served([.. AppClient, "--oauth2-allow-plain-pkce", "--no-oauth2-allow-plain-pkce", SecureUrl]).OAuth2AllowPlainPkce);

    [TestMethod]
    [DataRow("--oauth2-token-format", "xml", "BadTokenFormat")]
    [DataRow("--oauth2-refresh-lifetime", "0", "BadRefreshLifetime")]
    [DataRow("--oauth2-refresh-lifetime", "31536001", "BadRefreshLifetime")]
    [DataRow("--oauth2-refresh-lifetime", "-5", "BadRefreshLifetime")]
    [DataRow("--oauth2-refresh-lifetime", "ten", "BadRefreshLifetime")]
    [DataRow("--oauth2-seed", "abc", "BadSeed")]
    [DataRow("--oauth2-issuer", "ftp://idp.example", "BadIssuer")]
    [DataRow("--oauth2-issuer", "https://idp.example/", "BadIssuer")]
    [DataRow("--oauth2-issuer", "https://idp.example/?q=1", "BadIssuer")]
    [DataRow("--oauth2-issuer", "https://idp.example/#f", "BadIssuer")]
    [DataRow("--oauth2-issuer", "not a url", "BadIssuer")]
    [DataRow("--oauth2-issuer", "/relative", "BadIssuer")]
    public void Parse_AnArgumentOutsideItsGrammar_IsRefused(string option, string argument, string reasonName) =>
        AssertRefused([.. AppClient, option, argument, SecureUrl], ReasonText(reasonName));

    [TestMethod]
    public void Parse_AnIssuerOver256Characters_IsRefused() =>
        AssertRefused([.. AppClient, "--oauth2-issuer", "https://idp.example/" + new string('x', 256), SecureUrl], OAuth2OpenIdOptionReader.BadIssuer);

    [TestMethod]
    public void Parse_AnHttpIssuer_NeedsAllowHttp()
    {
        AssertRefused([.. AppClient, "--oauth2-issuer", "http://idp.example", SecureUrl], OAuth2OpenIdOptionReader.NeedsAllowHttpForHttpIssuer);
        Assert.AreEqual(
            "http://idp.example",
            Served([.. AppClient, "--oauth2-issuer", "http://idp.example", "--oauth2-allow-http", SecureUrl]).OAuth2Issuer);
    }

    [TestMethod]
    [DataRow("--oauth2-redirect-uri", "app=https://a.example/cb")]
    [DataRow("--oauth2-user", "alice")]
    [DataRow("--oauth2-signing-key", "key.pem")]
    [DataRow("--oauth2-issuer", "https://idp.example")]
    [DataRow("--oauth2-token-format", "jwt")]
    [DataRow("--oauth2-refresh-lifetime", "60")]
    [DataRow("--oauth2-allow-plain-pkce", null)]
    [DataRow("--oauth2-seed", "1")]
    public void Parse_AnOpenIdConnectOptionWithoutAClient_IsRefusedAsNeedingOne(string option, string? argument) =>
        AssertRefused(argument is null ? [option, SecureUrl] : [option, argument, SecureUrl], OAuth2OptionReader.NeedsAClient);

    [TestMethod]
    public void Parse_APublicClientOnAPlainHttpListenUrl_NeedsAllowHttp()
    {
        AssertRefused(["--oauth2-public-client", "pub", PlainUrl], OAuth2OptionReader.NeedsSecureListener);
        Assert.HasCount(1, Served("--oauth2-public-client", "pub", "--oauth2-allow-http", PlainUrl).OAuth2PublicClients);
    }

    [TestMethod]
    public void Parse_OptionsFromAConfigFile_EqualTheSameOptionsOnTheCommandLine()
    {
        var result = CommandLineParser.Parse(
            ["-K", "a.cfg", SecureUrl],
            [],
            new FakeConfigFileSource(("a.cfg", "oauth2-public-client = pub\noauth2-redirect-uri = pub=https://a.example/cb\noauth2-user = alice;name=Al\noauth2-seed = 5\n")));

        Assert.AreEqual(CommandLineOutcome.Serve, result.Outcome, result.Failure?.Message);
        Assert.AreEqual("pub", result.CommandLine!.OAuth2PublicClients.Single());
        Assert.AreEqual("alice", result.CommandLine.OAuth2Users.Single().Account);
        Assert.AreEqual(5L, result.CommandLine.OAuth2Seed);
    }

    [TestMethod]
    public void Parse_AUserClaim_IsKeptAsGiven() =>
        Assert.AreEqual("a@b", Served([.. AppClient, "--oauth2-user", "alice;email=a@b", SecureUrl]).OAuth2Users.Single().Claims["email"]);

    [TestMethod]
    public void OpenIdConnectOptions_AreEachInTheNeedsAClientList() =>
        CollectionAssert.IsSubsetOf(
            OAuth2OpenIdOptionReader.OpenIdConnectOptions.Where(name => name != "oauth2-public-client").ToArray(),
            OAuth2OpenIdOptionReader.OptionsThatNeedAClient);

    private static string ReasonText(string reasonName) => reasonName switch
    {
        "BadUser" => OAuth2OpenIdOptionReader.BadUser,
        "UnknownClaim" => OAuth2OpenIdOptionReader.UnknownClaim,
        "BadClaimValue" => OAuth2OpenIdOptionReader.BadClaimValue,
        "DuplicateClaim" => OAuth2OpenIdOptionReader.DuplicateClaim,
        "BadTokenFormat" => OAuth2OpenIdOptionReader.BadTokenFormat,
        "BadRefreshLifetime" => OAuth2OpenIdOptionReader.BadRefreshLifetime,
        "BadSeed" => OAuth2OpenIdOptionReader.BadSeed,
        _ => OAuth2OpenIdOptionReader.BadIssuer,
    };

    private static void AssertRefused(string[] arguments, string message)
    {
        var result = CommandLineParser.Parse(arguments);

        Assert.AreEqual(CommandLineOutcome.Refused, result.Outcome);
        Assert.AreEqual(SurlExitCode.FailedInit, result.Failure!.ExitCode);
        StringAssert.EndsWith(result.Failure.Message, message.TrimStart('(', '2', ')', ' '));
    }

    private static SurlCommandLine Served(params string[] arguments)
    {
        var result = CommandLineParser.Parse(arguments);

        Assert.AreEqual(CommandLineOutcome.Serve, result.Outcome, result.Failure?.Message);

        return result.CommandLine!;
    }
}
