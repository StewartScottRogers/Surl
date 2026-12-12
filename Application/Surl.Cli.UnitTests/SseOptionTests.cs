using Surl.Protocol.Abstractions;

namespace Surl.Cli;

/// <summary><c>--sse</c> read into <see cref="SurlCommandLine.EventStreams"/> (ADR-0220 decision 11, BL-2718).</summary>
[TestClass]
public sealed class SseOptionTests
{
    private const string Url = "http://127.0.0.1:8080/";

    [TestMethod]
    public void Parse_NoSse_HasNoEventStreams() =>
        Assert.IsEmpty(Served(Url).EventStreams);

    [TestMethod]
    public void Parse_Sse_ReadsPathAndFile()
    {
        var stream = Served("--sse", "/events=events.txt", Url).EventStreams.Single();

        Assert.AreEqual("/events", stream.StreamPath);
        Assert.AreEqual("events.txt", stream.File);
    }

    [TestMethod]
    public void Parse_SseSplitsAtTheFirstEquals_AndKeepsLaterEqualsInTheFile()
    {
        var stream = Served("--sse=/a=b=c.txt", Url).EventStreams.Single();

        Assert.AreEqual("/a", stream.StreamPath);
        Assert.AreEqual("b=c.txt", stream.File);
    }

    [TestMethod]
    public void Parse_SeveralSse_AreKeptInOrder()
    {
        var streams = Served("--sse", "/a=a.txt", "--sse", "/b=b.txt", Url).EventStreams;

        CollectionAssert.AreEqual(
            new[] { new ConfiguredEventStream("/a", "a.txt"), new("/b", "b.txt") }, streams.ToArray());
    }

    [TestMethod]
    [DataRow("noequals", "needs <path>=<file>")]
    [DataRow("/events=", "needs <path>=<file>")]
    [DataRow("events=file.txt", "the stream path must start with /")]
    [DataRow("=file.txt", "the stream path must start with /")]
    [DataRow("/ev*=file.txt", "the stream path must not hold *, ?, #, a space or a control character")]
    [DataRow("/ev?x=file.txt", "the stream path must not hold *, ?, #, a space or a control character")]
    [DataRow("/ev#x=file.txt", "the stream path must not hold *, ?, #, a space or a control character")]
    [DataRow("/ev ents=file.txt", "the stream path must not hold *, ?, #, a space or a control character")]
    [DataRow("/ev\u0001ents=file.txt", "the stream path must not hold *, ?, #, a space or a control character")]
    public void Parse_BadSse_IsRefusedExitTwo(string item, string reason)
    {
        var result = CommandLineParser.Parse(["--sse", item, Url]);

        Assert.AreEqual(CommandLineOutcome.Refused, result.Outcome);
        Assert.AreEqual(SurlExitCode.FailedInit, result.Failure?.ExitCode);
        Assert.AreEqual("option --sse: " + reason, result.Failure?.Message);
    }

    [TestMethod]
    public void Parse_SameStreamPathTwice_IsRefused()
    {
        var result = CommandLineParser.Parse(["--sse", "/events=a.txt", "--sse", "/events=b.txt", Url]);

        Assert.AreEqual("option --sse: the stream path is given twice", result.Failure?.Message);
        Assert.AreEqual(SurlExitCode.FailedInit, result.Failure?.ExitCode);
    }

    [TestMethod]
    public void Parse_SixtyFourSse_AreServed() =>
        Assert.HasCount(64, Served([.. SseArguments(64), Url]).EventStreams);

    [TestMethod]
    public void Parse_SixtyFiveSse_IsRefused()
    {
        var result = CommandLineParser.Parse([.. SseArguments(65), Url]);

        Assert.AreEqual("option --sse: no more than 64 streams", result.Failure?.Message);
        Assert.AreEqual(SurlExitCode.FailedInit, result.Failure?.ExitCode);
    }

    [TestMethod]
    public void Parse_SseFromAConfigFile_EqualsTheSameItemOnTheCommandLine()
    {
        var fromFile = CommandLineParser.Parse(["-K", "a.cfg", Url], [], new FakeConfigFileSource(("a.cfg", "sse = \"/events=events.txt\"\n")));

        Assert.AreEqual(CommandLineOutcome.Serve, fromFile.Outcome, fromFile.Failure?.Message);
        Assert.IsNotNull(fromFile.CommandLine);
        CollectionAssert.AreEqual(
            Served("--sse", "/events=events.txt", Url).EventStreams.ToArray(), fromFile.CommandLine.EventStreams.ToArray());
    }

    [TestMethod]
    public void Read_NullArgument_Throws() =>
        Assert.ThrowsExactly<ArgumentNullException>(() => ConfiguredEventStreamReader.Read(null!, out _));

    [TestMethod]
    public void RefuseLatest_NullList_Throws() =>
        Assert.ThrowsExactly<ArgumentNullException>(() => ConfiguredEventStreamReader.RefuseLatest(null!));

    private static IEnumerable<string> SseArguments(int count) =>
        Enumerable.Range(0, count).SelectMany(index => new[] { "--sse", $"/s{index}=s{index}.txt" });

    private static SurlCommandLine Served(params string[] arguments)
    {
        var result = CommandLineParser.Parse(arguments);

        Assert.AreEqual(CommandLineOutcome.Serve, result.Outcome, result.Failure?.Message);
        Assert.IsNotNull(result.CommandLine);
        return result.CommandLine;
    }
}
