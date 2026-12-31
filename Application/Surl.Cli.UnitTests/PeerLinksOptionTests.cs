using Surl.Protocol.Abstractions;

namespace Surl.Cli;

/// <summary>
/// <c>--allow-peer-links</c> read into <see cref="SurlCommandLine.AllowPeerLinks"/>, on the command line and in a
/// <c>-K</c> file (ADR-0242 decision 1, BL-3116).
/// </summary>
[TestClass]
public sealed class PeerLinksOptionTests
{
    private const string Url = "sftp://127.0.0.1:2222/";

    [TestMethod]
    public void Parse_NoPeerLinksOption_IsOff() =>
        Assert.IsFalse(Served(Url).AllowPeerLinks);

    [TestMethod]
    public void Parse_AllowPeerLinks_IsOn() =>
        Assert.IsTrue(Served("--allow-peer-links", Url).AllowPeerLinks);

    [TestMethod]
    public void Parse_AllowPeerLinks_ImpliesNeitherUploadsNorHostLinks()
    {
        var commandLine = Served("--allow-peer-links", Url);

        Assert.IsFalse(commandLine.AllowUploads);
        Assert.IsFalse(commandLine.FollowSymlinks);
    }

    [TestMethod]
    public void Parse_NoAllowPeerLinks_TurnsItOffAgain() =>
        Assert.IsFalse(Served("--allow-peer-links", "--no-allow-peer-links", Url).AllowPeerLinks);

    [TestMethod]
    public void Parse_AllowPeerLinksInAConfigFile_IsOn()
    {
        var result = CommandLineParser.Parse(["-K", "surl.conf", Url], [], new FakeConfigFileSource(("surl.conf", "allow-peer-links\n")));

        Assert.AreEqual(CommandLineOutcome.Serve, result.Outcome, result.Failure?.Message);
        Assert.IsTrue(result.CommandLine!.AllowPeerLinks);
    }

    private static SurlCommandLine Served(params string[] arguments)
    {
        var result = CommandLineParser.Parse(arguments);

        Assert.AreEqual(CommandLineOutcome.Serve, result.Outcome, result.Failure?.Message);
        return result.CommandLine!;
    }
}
