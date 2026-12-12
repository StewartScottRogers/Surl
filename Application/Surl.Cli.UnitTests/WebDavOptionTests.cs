using Surl.Protocol.Abstractions;

namespace Surl.Cli;

/// <summary><c>--webdav</c> read into <see cref="SurlCommandLine"/> (ADR-0213 decision 3, BL-2653).</summary>
[TestClass]
public sealed class WebDavOptionTests
{
    private const string Url = "http://127.0.0.1:8080/";

    [TestMethod]
    public void Parse_NoWebDavOption_LeavesWebDavOff() =>
        Assert.IsFalse(Served(Url).WebDav);

    [TestMethod]
    public void Parse_WebDav_TurnsItOn() =>
        Assert.IsTrue(Served("--webdav", Url).WebDav);

    [TestMethod]
    public void Parse_WebDavGivenTwice_IsTheSameAsOnce() =>
        Assert.IsTrue(Served("--webdav", "--webdav", Url).WebDav);

    [TestMethod]
    public void Parse_NegatedWebDav_IsRefusedAsNoSuchOption()
    {
        var result = CommandLineParser.Parse(["--no-webdav", Url]);

        Assert.AreEqual(CommandLineOutcome.Refused, result.Outcome);
        Assert.AreEqual(SurlExitCode.FailedInit, result.Failure!.ExitCode);
    }

    [TestMethod]
    public void Parse_WebDavWithAnArgument_IsRefused()
    {
        var result = CommandLineParser.Parse(["--webdav=yes", Url]);

        Assert.AreEqual(CommandLineOutcome.Refused, result.Outcome);
    }

    [TestMethod]
    public void Option_IsAFlagInTheHttpTestingAndSecurityCategories()
    {
        var option = CommandLineOptions.All.Single(row => row.LongName == "webdav");

        Assert.IsNull(option.Help.ArgumentName);
        CollectionAssert.AreEquivalent(new[] { "http", "security", "testing" }, option.Help.Categories.ToArray());
    }

    private static SurlCommandLine Served(params string[] arguments)
    {
        var result = CommandLineParser.Parse(arguments);

        Assert.AreEqual(CommandLineOutcome.Serve, result.Outcome, result.Failure?.Message);
        return result.CommandLine!;
    }
}
