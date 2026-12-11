using Surl.Protocol.Abstractions;

namespace Surl.Cli;

/// <summary>
/// <c>--oauth2-client</c>, <c>--oauth2-token-path</c>, <c>--oauth2-token-lifetime</c> and <c>--oauth2-allow-http</c> read into
/// <see cref="SurlCommandLine"/>, and their refusals (ADR-0211 decision 3, BL-2627).
/// </summary>
[TestClass]
public sealed class OAuth2OptionTests
{
    private const string SecureUrl = "https://127.0.0.1:8080/";
    private const string PlainUrl = "http://127.0.0.1:8080/";
    private const string Secret = "s3cret-VALUE";

    [TestMethod]
    public void Parse_NoOAuth2Option_HasNoClientAndTheDefaults()
    {
        var commandLine = Served(PlainUrl);

        Assert.IsEmpty(commandLine.OAuth2Clients);
        Assert.AreEqual("/oauth2/token", commandLine.OAuth2TokenPath);
        Assert.AreEqual(3600, commandLine.OAuth2TokenLifetimeSeconds);
        Assert.IsFalse(commandLine.OAuth2AllowHttp);
    }

    [TestMethod]
    public void Parse_OneClient_SplitsAtTheFirstColon()
    {
        var commandLine = Served("--oauth2-client", "app:s3:cret", SecureUrl);

        Assert.AreEqual(new OAuth2ClientCredential("app", "s3:cret"), commandLine.OAuth2Clients.Single());
    }

    [TestMethod]
    public void Parse_SeveralClients_AreKeptInOrder()
    {
        var commandLine = Served("--oauth2-client", "a:1", "--oauth2-client=b:2", SecureUrl);

        CollectionAssert.AreEqual(new[] { "a", "b" }, commandLine.OAuth2Clients.Select(client => client.Id).ToArray());
    }

    [TestMethod]
    public void ToString_OfAClient_NamesNoSecret() =>
        Assert.DoesNotContain(Secret, new OAuth2ClientCredential("app", Secret).ToString());

    [TestMethod]
    public void Parse_PathAndLifetime_AreRead()
    {
        var commandLine = Served("--oauth2-client", "a:1", "--oauth2-token-path", "/t/x", "--oauth2-token-lifetime", "60", SecureUrl);

        Assert.AreEqual("/t/x", commandLine.OAuth2TokenPath);
        Assert.AreEqual(60, commandLine.OAuth2TokenLifetimeSeconds);
    }

    [TestMethod]
    public void Parse_AllowHttp_LetsAPlainHttpListenerServeAndCanBeTurnedOff()
    {
        Assert.IsTrue(Served("--oauth2-client", "a:1", "--oauth2-allow-http", PlainUrl).OAuth2AllowHttp);
        AssertRefused(["--oauth2-client", "a:1", "--oauth2-allow-http", "--no-oauth2-allow-http", PlainUrl], OAuth2OptionReader.NeedsSecureListener);
    }

    [TestMethod]
    public void Parse_ClientOnAPlainHttpListenerWithoutAllowHttp_IsRefusedWithExit2() =>
        AssertRefused(["--oauth2-client", "a:1", PlainUrl], OAuth2OptionReader.NeedsSecureListener);

    [TestMethod]
    [DataRow("noColon", OAuth2OptionReader.NeedsIdColonSecret)]
    [DataRow(":secret", OAuth2OptionReader.BadId)]
    [DataRow("id:", OAuth2OptionReader.BadSecret)]
    [DataRow("bad\tid:x", OAuth2OptionReader.BadId)]
    [DataRow("id:bad\nsecret", OAuth2OptionReader.BadSecret)]
    public void Parse_MalformedClient_IsRefusedAndNeverEchoesTheSecret(string argument, string reason)
    {
        var result = CommandLineParser.Parse(["--oauth2-client", argument, SecureUrl]);

        Assert.AreEqual(CommandLineOutcome.Refused, result.Outcome);
        Assert.AreEqual(SurlExitCode.FailedInit, result.Failure!.ExitCode);
        Assert.AreEqual($"option --oauth2-client: {reason}", result.Failure.Message);
    }

    [TestMethod]
    public void Parse_TooLongIdOrSecret_IsRefused()
    {
        Assert.AreEqual(OAuth2OptionReader.BadId, OAuth2OptionReader.ReadClient(new string('a', 129) + ":x", out _));
        Assert.AreEqual(OAuth2OptionReader.BadSecret, OAuth2OptionReader.ReadClient("a:" + new string('x', 257), out _));
        Assert.IsNull(OAuth2OptionReader.ReadClient(new string('a', 128) + ":" + new string('x', 256), out _));
    }

    [TestMethod]
    public void Parse_DuplicateId_IsRefusedWithoutEchoingTheSecret()
    {
        var result = CommandLineParser.Parse(["--oauth2-client", "a:" + Secret, "--oauth2-client", "a:other", SecureUrl]);

        Assert.AreEqual($"option --oauth2-client: {OAuth2OptionReader.DuplicateId}", result.Failure!.Message);
        Assert.DoesNotContain(Secret, result.Failure.Message);
    }

    [TestMethod]
    public void Parse_SixtyFiveClients_AreRefusedAndSixtyFourAreNot()
    {
        string[] Clients(int count) => [.. Enumerable.Range(0, count).SelectMany(n => new[] { "--oauth2-client", $"c{n}:x" })];

        Assert.HasCount(64, Served([.. Clients(64), SecureUrl]).OAuth2Clients);
        var result = CommandLineParser.Parse([.. Clients(65), SecureUrl]);
        Assert.AreEqual($"option --oauth2-client: {OAuth2OptionReader.TooManyClients}", result.Failure!.Message);
    }

    [TestMethod]
    [DataRow("")]
    [DataRow("/")]
    [DataRow("token")]
    [DataRow("/a?b")]
    [DataRow("/a#b")]
    [DataRow("/a/../b")]
    [DataRow("/a b")]
    public void Parse_BadTokenPath_IsRefused(string path)
    {
        var result = CommandLineParser.Parse(["--oauth2-client", "a:1", "--oauth2-token-path", path, SecureUrl]);

        Assert.AreEqual(CommandLineOutcome.Refused, result.Outcome);
    }

    [TestMethod]
    public void ReadTokenPath_TooLong_IsRefusedAndTheLimitIsAccepted()
    {
        Assert.IsNotNull(OAuth2OptionReader.ReadTokenPath("/" + new string('a', 256), out _));
        Assert.IsNull(OAuth2OptionReader.ReadTokenPath("/" + new string('a', 255), out _));
    }

    [TestMethod]
    [DataRow("0")]
    [DataRow("31536001")]
    [DataRow("-1")]
    [DataRow("abc")]
    [DataRow("99999999999")]
    public void Parse_LifetimeOutOfRange_IsRefused(string seconds)
    {
        var result = CommandLineParser.Parse(["--oauth2-client", "a:1", "--oauth2-token-lifetime", seconds, SecureUrl]);

        Assert.AreEqual($"option --oauth2-token-lifetime: {OAuth2OptionReader.BadLifetime}", result.Failure!.Message);
    }

    [TestMethod]
    public void Parse_LifetimeLimits_AreAccepted()
    {
        Assert.AreEqual(1, Served("--oauth2-client", "a:1", "--oauth2-token-lifetime", "1", SecureUrl).OAuth2TokenLifetimeSeconds);
        Assert.AreEqual(31_536_000, Served("--oauth2-client", "a:1", "--oauth2-token-lifetime", "31536000", SecureUrl).OAuth2TokenLifetimeSeconds);
    }

    [TestMethod]
    [DataRow("--oauth2-token-path", "/t")]
    [DataRow("--oauth2-token-lifetime", "5")]
    [DataRow("--oauth2-allow-http", null)]
    public void Parse_ProviderOptionWithoutAClient_IsRefusedAsNeedingOne(string option, string? argument) =>
        AssertRefused(argument is null ? [option, SecureUrl] : [option, argument, SecureUrl], OAuth2OptionReader.NeedsAClient);

    [TestMethod]
    public void Parse_OptionsFromAConfigFile_EqualTheSameOptionsOnTheCommandLine()
    {
        var fromFile = CommandLineParser.Parse(
            ["-K", "a.cfg", SecureUrl],
            [],
            new FakeConfigFileSource(("a.cfg", "oauth2-client = app:s3cret\noauth2-token-lifetime = 90\n")));

        Assert.AreEqual(CommandLineOutcome.Serve, fromFile.Outcome, fromFile.Failure?.Message);
        Assert.AreEqual(new OAuth2ClientCredential("app", "s3cret"), fromFile.CommandLine!.OAuth2Clients.Single());
        Assert.AreEqual(90, fromFile.CommandLine.OAuth2TokenLifetimeSeconds);
    }

    [TestMethod]
    public void RefuseLatest_AnEarlierClientOfAnotherId_RefusesNothing() =>
        Assert.IsNull(OAuth2OptionReader.RefuseLatest([new("a", "1"), new("b", "2")]));

    private static void AssertRefused(string[] arguments, string message)
    {
        var result = CommandLineParser.Parse(arguments);

        Assert.AreEqual(CommandLineOutcome.Refused, result.Outcome);
        Assert.AreEqual(new CommandLineFailure(SurlExitCode.FailedInit, message), result.Failure);
    }

    private static SurlCommandLine Served(params string[] arguments)
    {
        var result = CommandLineParser.Parse(arguments);

        Assert.AreEqual(CommandLineOutcome.Serve, result.Outcome, result.Failure?.Message);
        return result.CommandLine!;
    }
}