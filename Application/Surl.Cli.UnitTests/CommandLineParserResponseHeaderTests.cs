using Surl.Protocol.Abstractions;

namespace Surl.Cli;

/// <summary><c>--add-header</c> read into <see cref="SurlCommandLine.ResponseHeaders"/> (ADR-0209, BL-2618).</summary>
[TestClass]
public sealed class CommandLineParserResponseHeaderTests
{
    private const string Url = "http://127.0.0.1:8080/";

    [TestMethod]
    public void Parse_NoAddHeader_HasNoResponseHeaders() =>
        Assert.IsEmpty(Served(Url).ResponseHeaders);

    [TestMethod]
    public void Parse_AddHeader_ReadsPatternNameAndTrimmedValue()
    {
        var header = Served("--add-header", "/api/*=Cache-Status:  \tsurl; hit \t", Url).ResponseHeaders.Single();

        Assert.AreEqual("/api/*", header.PathPattern);
        Assert.AreEqual("Cache-Status", header.Name);
        Assert.AreEqual("surl; hit", header.Value);
    }

    [TestMethod]
    public void Parse_AddHeaderWithEmptyValueAndEqualsInValue_KeepsThem()
    {
        var headers = Served("--add-header", "*=X-Empty:", "--add-header=*=Link: <a>; rel=\"b=c\"", Url).ResponseHeaders;

        Assert.AreEqual(string.Empty, headers[0].Value);
        Assert.AreEqual("<a>; rel=\"b=c\"", headers[1].Value);
    }

    [TestMethod]
    public void Parse_SeveralAddHeaders_AreKeptInOrder()
    {
        var headers = Served("--add-header", "*=A: 1", "--add-header", "/x=B: 2", "--add-header", "*=A: 3", Url).ResponseHeaders;

        CollectionAssert.AreEqual(
            new[] { new ConfiguredResponseHeader("*", "A", "1"), new("/x", "B", "2"), new("*", "A", "3") },
            headers.ToArray());
    }

    [TestMethod]
    [DataRow("noequals", "needs <pattern>=<Name>: <value>")]
    [DataRow("*=nocolon", "needs <pattern>=<Name>: <value>")]
    [DataRow("a.txt=X: 1", "the path pattern must be * or start with /")]
    [DataRow("=X: 1", "the path pattern must be * or start with /")]
    [DataRow("*=: 1", "the field name must be letters, digits and - only")]
    [DataRow("*=Bad Name: 1", "the field name must be letters, digits and - only")]
    [DataRow("*=Content-Length: 1", "the field Content-Length is set by the server")]
    [DataRow("*=content-type: 1", "the field content-type is set by the server")]
    [DataRow("*=Set-Cookie: secret", "the field Set-Cookie is set by the server, use --set-cookie")]
    [DataRow("*=X: line\r\nSecond: 1", "the field value must be one line of text")]
    [DataRow("*=X: a\nb", "the field value must be one line of text")]
    [DataRow("*=X: a\0b", "the field value must be one line of text")]
    public void Parse_BadAddHeader_IsRefusedExitTwoWithoutEchoingTheValue(string item, string reason)
    {
        var result = CommandLineParser.Parse(["--add-header", item, Url]);

        Assert.AreEqual(CommandLineOutcome.Refused, result.Outcome);
        Assert.IsNotNull(result.Failure);
        Assert.AreEqual(SurlExitCode.FailedInit, result.Failure.ExitCode);
        Assert.AreEqual("option --add-header: " + reason, result.Failure.Message);
        Assert.DoesNotContain("secret", result.Failure.Message.Replace("Set-Cookie", string.Empty, StringComparison.Ordinal));
    }

    [TestMethod]
    public void Parse_AddHeaderPastTheItemLimit_IsRefused()
    {
        var result = CommandLineParser.Parse(["--add-header", "*=X: " + new string('v', 4100), Url]);

        Assert.AreEqual("option --add-header: the item is too long", result.Failure?.Message);
        Assert.AreEqual(SurlExitCode.FailedInit, result.Failure?.ExitCode);
    }

    [TestMethod]
    public void Parse_SixtyFourAddHeaders_AreServed() =>
        Assert.HasCount(64, Served([.. HeaderArguments(64), Url]).ResponseHeaders);

    [TestMethod]
    public void Parse_SixtyFiveAddHeaders_IsRefused()
    {
        var result = CommandLineParser.Parse([.. HeaderArguments(65), Url]);

        Assert.AreEqual("option --add-header: no more than 64 fields", result.Failure?.Message);
        Assert.AreEqual(SurlExitCode.FailedInit, result.Failure?.ExitCode);
    }

    [TestMethod]
    public void Parse_AddHeaderFromAConfigFile_EqualsTheSameItemOnTheCommandLine()
    {
        var fromFile = CommandLineParser.Parse(["-K", "a.cfg", Url], [], new FakeConfigFileSource(("a.cfg", "add-header = \"*=Cache-Status: surl; hit\"\n")));
        var fromCommandLine = Served("--add-header", "*=Cache-Status: surl; hit", Url);

        Assert.AreEqual(CommandLineOutcome.Serve, fromFile.Outcome, fromFile.Failure?.Message);
        Assert.IsNotNull(fromFile.CommandLine);
        CollectionAssert.AreEqual(fromCommandLine.ResponseHeaders.ToArray(), fromFile.CommandLine.ResponseHeaders.ToArray());
    }

    [TestMethod]
    public void Read_RefusedItem_GivesAnEmptyPlaceholder()
    {
        var problem = ConfiguredResponseHeaderReader.Read("nope", out var value);

        Assert.IsNotNull(problem);
        Assert.AreEqual(string.Empty, value.Name);
    }

    [TestMethod]
    public void Read_NullArgument_Throws() =>
        Assert.ThrowsExactly<ArgumentNullException>(() => ConfiguredResponseHeaderReader.Read(null!, out _));

    private static IEnumerable<string> HeaderArguments(int count) =>
        Enumerable.Range(0, count).SelectMany(index => new[] { "--add-header", $"*=X-{index}: v" });

    private static SurlCommandLine Served(params string[] arguments)
    {
        var result = CommandLineParser.Parse(arguments);

        Assert.AreEqual(CommandLineOutcome.Serve, result.Outcome, result.Failure?.Message);
        Assert.IsNotNull(result.CommandLine);
        return result.CommandLine;
    }
}
