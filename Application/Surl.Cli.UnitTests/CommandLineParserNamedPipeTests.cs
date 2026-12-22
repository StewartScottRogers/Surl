using Surl.Protocol.Abstractions;

namespace Surl.Cli;

/// <summary>
/// <c>--named-pipe</c> read into <see cref="SurlCommandLine.NamedPipe"/> and the one listen URL's
/// <see cref="ListenUrl.NamedPipe"/>, and its refusals (ADR-0217, decisions 1 and 3). Every test here
/// passes on every platform: the option is read everywhere, and only binding it is Windows-only.
/// </summary>
[TestClass]
public sealed class CommandLineParserNamedPipeTests
{
    private const string Url = "http://localhost/";

    [TestMethod]
    public void Parse_NoNamedPipe_ListensOnTcp()
    {
        var commandLine = Served(Url);

        Assert.IsNull(commandLine.NamedPipe);
        Assert.IsNull(commandLine.ListenUrls[0].NamedPipe);
    }

    [TestMethod]
    public void Parse_NamedPipe_SetsThePipeOnTheListenUrl()
    {
        var commandLine = Served("--named-pipe", "surl-test", Url);

        var expected = new NamedPipeAddress("surl-test");
        Assert.AreEqual(expected, commandLine.NamedPipe);
        Assert.AreEqual(new ListenUrl("http", "localhost", 80) { NamedPipe = expected }, commandLine.ListenUrls.Single());
    }

    [TestMethod]
    public void Parse_NamedPipeAfterTheListenUrl_SetsItAsWell() =>
        Assert.AreEqual(new NamedPipeAddress("surl-test"), Served(Url, "--named-pipe=surl-test").ListenUrls[0].NamedPipe);

    [TestMethod]
    [DataRow(@"\\.\pipe\surl-test", "surl-test", DisplayName = "Full name, the prefix removed")]
    [DataRow(@"\\.\PIPE\surl-test", "surl-test", DisplayName = "Full name, the prefix in any case")]
    [DataRow("*", "*", DisplayName = "A name surl chooses")]
    public void Parse_NamedPipeName_IsReadAsTheAddressReadsIt(string argument, string name) =>
        Assert.AreEqual(name, Served("--named-pipe", argument, Url).NamedPipe!.Name);

    [TestMethod]
    public void Parse_NamedPipeGivenTwice_TheLastWins() =>
        Assert.AreEqual(new NamedPipeAddress("second"), Served("--named-pipe", "first", "--named-pipe", "second", Url).NamedPipe);

    [TestMethod]
    public void Parse_NamedPipeWithoutItsArgument_IsRefused() =>
        AssertRefused([Url, "--named-pipe"], $"option --named-pipe: {CommandLineParser.RequiresParameter}");

    [TestMethod]
    [DataRow("", "the pipe name is empty")]
    [DataRow(@"\\.\pipe\", "the pipe name is empty")]
    [DataRow(@"a\b", "the pipe name holds a backslash")]
    [DataRow("a/b", "the pipe name holds a slash")]
    [DataRow("a\tb", "the pipe name holds a control character")]
    public void Parse_NamedPipeWithAnInvalidName_IsRefusedWithTheAddressReason(string argument, string reason) =>
        AssertRefused(["--named-pipe", argument, Url], $"option --named-pipe: {reason}");

    [TestMethod]
    public void Parse_NamedPipeWithANameOver256Characters_IsRefused() =>
        AssertRefused(["--named-pipe", new string('a', 257), Url], "option --named-pipe: the pipe name is longer than 256 characters");

    [TestMethod]
    [DataRow("http")]
    [DataRow("https")]
    [DataRow("ftp")]
    [DataRow("smtp")]
    [DataRow("imap")]
    [DataRow("ws")]
    public void Parse_NamedPipeWithAStreamScheme_IsServedOnThatSchemesListenUrl(string scheme) =>
        Assert.AreEqual(new NamedPipeAddress("p"), Served("--named-pipe", "p", $"{scheme}://localhost/").ListenUrls.Single().NamedPipe);

    [TestMethod]
    public void Parse_NamedPipeWithTwoListenUrls_IsRefused() =>
        AssertRefused(["--named-pipe", "p", Url, "https://localhost/"], "option --named-pipe: serves one listen URL, and 2 were given");

    [TestMethod]
    [DataRow("tftp")]
    [DataRow("coap")]
    [DataRow("coaps")]
    [DataRow("dns")]
    public void Parse_NamedPipeWithAUdpScheme_IsRefusedAsUdp(string scheme)
    {
        var failure = Refused(["--named-pipe", "p", $"{scheme}://localhost/"], [scheme]);

        Assert.AreEqual($"option --named-pipe: {scheme} listens on UDP", failure.Message);
    }

    [TestMethod]
    public void Parse_NamedPipeWithHttp3_IsRefusedAsUdp() =>
        AssertRefused(["--http3", "--named-pipe", "p", "https://localhost/"], "option --named-pipe: --http3 listens on UDP");

    [TestMethod]
    public void Parse_NamedPipeWithAProxyListenUrl_IsRefusedAsAProxy() =>
        AssertRefused(["--named-pipe", "p", "-x", "socks5h://localhost"], "option --named-pipe: cannot be used with --proxy");

    [TestMethod]
    [DataRow("--unix-socket", "a.sock", "--unix-socket")]
    [DataRow("--abstract-unix-socket", "a", "--abstract-unix-socket")]
    public void Parse_NamedPipeWithAUnixSocket_IsRefusedInEitherOrder(string option, string argument, string named)
    {
        AssertRefused(["--named-pipe", "p", option, argument, Url], $"option --named-pipe: cannot be used with {named}");
        AssertRefused([option, argument, "--named-pipe", "p", Url], $"option --named-pipe: cannot be used with {named}");
    }

    [TestMethod]
    public void Parse_NamedPipeWithNoListenUrl_IsRefusedForTheMissingUrl() =>
        Assert.AreEqual(CommandLineParser.NoUrlSpecified, Refused(["--named-pipe", "p"], []).Message);

    private static SurlCommandLine Served(params string[] arguments)
    {
        var result = CommandLineParser.Parse(arguments);

        Assert.AreEqual(CommandLineOutcome.Serve, result.Outcome, result.Failure?.Message);
        return result.CommandLine!;
    }

    private static CommandLineFailure Refused(string[] arguments, string[] extendedSchemes)
    {
        var result = CommandLineParser.Parse(arguments, extendedSchemes);

        Assert.AreEqual(CommandLineOutcome.Refused, result.Outcome);
        Assert.IsNotNull(result.Failure);
        Assert.AreEqual(SurlExitCode.FailedInit, result.Failure.ExitCode);
        Assert.IsTrue(result.Failure.FollowedByTryHelpLine);
        return result.Failure;
    }

    private static void AssertRefused(string[] arguments, string message) =>
        Assert.AreEqual(message, Refused(arguments, []).Message);
}
