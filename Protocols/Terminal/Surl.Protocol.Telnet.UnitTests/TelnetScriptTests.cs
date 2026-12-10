using System.Net;
using System.Text;
using Surl.Protocol.Abstractions;

namespace Surl.Protocol.Telnet;

/// <summary>
/// The scripted conversation (ADR-0205): what the server sends for a banner, a prompt and line rules, and what the script
/// holds, resets, snapshots and publishes.
/// </summary>
[TestClass]
public sealed class TelnetScriptTests
{
    private const string DefaultBanner = "surl TELNET server: each line is echoed back; quit ends the session.\r\n";

    private static readonly byte[] Opening = [255, 251, 3, 255, 253, 24, 255, 253, 35, 255, 253, 39, 255, 253, 31];

    public TestContext TestContext { get; set; } = null!;

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public async Task ServeAsync_ScriptedConversationRecordedFromUpstreamCurl_SendsTheBytesCurlPrintedUnchanged(bool oneBytePerRead)
    {
        var script = new TelnetScript();
        script.SetBanner("Welcome to router");
        script.SetPrompt("router> ");
        script.AddReply("show version", "version 1.2", null);
        var request = RecordedFixture.ReadRequestBytes("scripted-conversation");

        var (connection, _) = await ServeAsync(script, oneBytePerRead ? RecordedFixture.OneBytePerRead(request) : RecordedFixture.Whole(request));

        Assert.AreEqual("0", Encoding.ASCII.GetString(RecordedFixture.ReadBytes("scripted-conversation", "exitcode.txt")));
        CollectionAssert.AreEqual(RecordedFixture.ReadBytes("scripted-conversation", "replies.bin"), connection.WrittenBytes);
    }

    [TestMethod]
    public async Task ServeAsync_NothingScripted_AnswersAsTheDefaultServerDoes()
    {
        var (scripted, _) = await ServeAsync(new TelnetScript(), [Encoding.ASCII.GetBytes("hi\nquit\n")]);
        var (plain, _) = await ServeAsync(null, [Encoding.ASCII.GetBytes("hi\nquit\n")]);

        CollectionAssert.AreEqual(plain.WrittenBytes, scripted.WrittenBytes);
        StringAssert.EndsWith(Encoding.ASCII.GetString(plain.WrittenBytes), "hi\r\nbye\r\n");
    }

    [TestMethod]
    public async Task ServeAsync_EmptyBanner_SendsNoBanner()
    {
        var script = new TelnetScript();
        script.SetBanner(string.Empty);

        var (connection, _) = await ServeAsync(script, [Encoding.ASCII.GetBytes("quit\n")]);

        CollectionAssert.AreEqual(Opening, connection.WrittenBytes.Take(Opening.Length).ToArray());
        Assert.AreEqual("bye\r\n", Encoding.ASCII.GetString(connection.WrittenBytes.Skip(Opening.Length).ToArray()));
    }

    [TestMethod]
    public async Task ServeAsync_BannerOfSeveralLines_EachLineEndsCrlf()
    {
        var script = new TelnetScript();
        script.SetBanner("one\ntwo\r\nthree\r\n");

        var (connection, _) = await ServeAsync(script, [Encoding.ASCII.GetBytes("quit\n")]);

        Assert.AreEqual("one\r\ntwo\r\nthree\r\nbye\r\n", AfterOpening(connection));
    }

    [TestMethod]
    public async Task ServeAsync_Rules_FirstMatchAnswersAndAPrefixRuleMatchesTheStart()
    {
        var script = new TelnetScript();
        script.AddReply("show", "first", TelnetScript.PrefixMatch);
        script.AddReply("show version", "second", TelnetScript.ExactMatch);
        script.AddReply("Ping", "pong", null);

        var (connection, _) = await ServeAsync(script, [Encoding.ASCII.GetBytes("show version\nping\nPing\nquit\n")]);

        Assert.AreEqual(DefaultBanner + "first\r\nping\r\npong\r\nbye\r\n", AfterOpening(connection));
    }

    [TestMethod]
    public async Task ServeAsync_ReplyOfSeveralLinesOrNone_EndsEachLineCrlfOrSendsNothing()
    {
        var script = new TelnetScript();
        script.SetPrompt("> ");
        script.AddReply("a", "x\ny", null);
        script.AddReply("b", string.Empty, null);

        var (connection, _) = await ServeAsync(script, [Encoding.ASCII.GetBytes("a\nb\nquit\n")]);

        Assert.AreEqual(DefaultBanner + "> x\r\ny\r\n> > bye\r\n", AfterOpening(connection));
    }

    [TestMethod]
    public async Task ServeAsync_QuitLine_IsNeverAnsweredByARule()
    {
        var script = new TelnetScript();
        script.AddReply("quit", "never", TelnetScript.PrefixMatch);

        var (connection, _) = await ServeAsync(script, [Encoding.ASCII.GetBytes("quit\n")]);

        Assert.AreEqual(DefaultBanner + "bye\r\n", AfterOpening(connection));
        Assert.IsEmpty(script.ReceivedLines);
    }

    [TestMethod]
    public async Task ServeAsync_RuleAnswer_IsNotedAndTheLinesAreRecorded()
    {
        var script = new TelnetScript();
        script.AddReply("hello", "world", null);

        var (_, log) = await ServeAsync(script, [Encoding.ASCII.GetBytes("hello\nother\nquit\n")]);

        CollectionAssert.AreEqual(new[] { "The script's rule r1 answered the line." }, log.Notes.ToArray());
        CollectionAssert.AreEqual(
            new[] { new TelnetScriptedLine("hello", "r1"), new TelnetScriptedLine("other", null) },
            script.ReceivedLines.ToArray());
    }

    [TestMethod]
    public void Constructor_NullScript_Throws()
    {
        Assert.ThrowsExactly<ArgumentNullException>(() => new TelnetProtocolServer((TelnetScript)null!));
    }

    [TestMethod]
    [DataRow("", "r", null, "The line must be one line of text, not empty.")]
    [DataRow("a\nb", "r", null, "The line must be one line of text, not empty.")]
    [DataRow("a", "r", "regex", "The match must be exact or prefix.")]
    public void AddReply_ArgumentItCannotHold_RefusesAndAddsNothing(string line, string reply, string? match, string reason)
    {
        var script = new TelnetScript();

        var refusal = Assert.ThrowsExactly<ArgumentException>(() => script.AddReply(line, reply, match));

        StringAssert.StartsWith(refusal.Message, reason);
        Assert.IsEmpty(script.Rules);
    }

    [TestMethod]
    public void TextTooLong_IsRefused()
    {
        var script = new TelnetScript();
        var tooLong = new string('x', TelnetScript.MaxTextBytes + 1);

        StringAssert.Contains(Assert.ThrowsExactly<ArgumentException>(() => script.SetBanner(tooLong)).Message, "banner");
        StringAssert.Contains(Assert.ThrowsExactly<ArgumentException>(() => script.SetPrompt(tooLong)).Message, "prompt");
        StringAssert.Contains(Assert.ThrowsExactly<ArgumentException>(() => script.AddReply(tooLong, "r", null)).Message, "line");
        StringAssert.Contains(Assert.ThrowsExactly<ArgumentException>(() => script.AddReply("a", tooLong, null)).Message, "reply");
    }

    [TestMethod]
    public void AddReply_PastTheMostRules_IsRefused()
    {
        var script = new TelnetScript();
        for (var index = 0; index < TelnetScript.MaxRules; index++)
        {
            script.AddReply("a", "b", null);
        }

        var refusal = Assert.ThrowsExactly<ArgumentException>(() => script.AddReply("a", "b", null));

        StringAssert.StartsWith(refusal.Message, "The script already holds 1000 rules.");
    }

    [TestMethod]
    public void Answer_PastTheMostRecordedLines_RecordsNoMore()
    {
        var script = new TelnetScript();
        for (var index = 0; index < TelnetScript.MaxRecordedLines + 5; index++)
        {
            script.Answer("a"u8);
        }

        Assert.HasCount(TelnetScript.MaxRecordedLines, script.ReceivedLines);
    }

    [TestMethod]
    public void Changes_ArePublishedAsSeededStoreChanges()
    {
        var events = new RecordingPublisher();
        var script = new TelnetScript { Events = events, StoreName = new StoreName("telnet") };

        script.SetBanner("hi");
        script.SetPrompt("> ");
        script.AddReply("a", "bcd", null);

        CollectionAssert.AreEqual(new[] { "banner", "prompt", "r1" }, events.Changes.Select(change => change.Name).ToArray());
        CollectionAssert.AreEqual(new long?[] { 2, 2, 3 }, events.Changes.Select(change => change.ByteCount).ToArray());
        Assert.IsTrue(events.Changes.All(change => change.Change == StoreChange.Seeded));
    }

    [TestMethod]
    public void ResetSnapshotAndRestore_ForgetAndPutBackEverythingIncludingTheIdentifierCount()
    {
        var script = new TelnetScript();
        script.SetBanner("hi");
        script.SetPrompt("> ");
        script.AddReply("a", "b", null);
        script.Answer("a"u8);
        var (restore, byteCount) = script.TakeSnapshot();

        script.Reset();
        var afterReset = (script.Banner, script.Prompt, script.Rules.Count, script.ReceivedLines.Count, script.AddReply("c", "d", null).Id);
        restore();

        Assert.AreEqual((null, string.Empty, 0, 0, "r1"), ((string?)afterReset.Banner, afterReset.Prompt, afterReset.Item3, afterReset.Item4, afterReset.Id));
        Assert.AreEqual("hi", script.Banner);
        Assert.AreEqual("> ", script.Prompt);
        Assert.AreEqual("a", script.Rules.Single().Line);
        Assert.AreEqual("r2", script.AddReply("e", "f", null).Id);
        Assert.AreEqual(2 + 2 + 1 + 1 + 1, byteCount);
        Assert.AreEqual(1, script.ReceivedLines.Count);
    }

    private static string AfterOpening(InMemoryConnection connection) =>
        Encoding.UTF8.GetString(connection.WrittenBytes.Skip(Opening.Length).ToArray());

    private async Task<(InMemoryConnection Connection, RecordingExchangeLog Log)> ServeAsync(TelnetScript? script, IEnumerable<ReadOnlyMemory<byte>> chunks)
    {
        var connection = new InMemoryConnection(chunks, peerHalfClosesWhenExhausted: true);
        var log = new RecordingExchangeLog();
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(TestContext.CancellationToken);
        timeout.CancelAfter(TimeSpan.FromSeconds(10));
        var context = new ExchangeContext(
            1,
            new ListenUrl("telnet", "127.0.0.1", 18623).WithBoundPort(18623),
            new IPEndPoint(IPAddress.Loopback, 18623),
            new IPEndPoint(IPAddress.Loopback, 50000),
            log,
            TimeProvider.System,
            timeout.Token)
        {
            Limits = ExchangeLimits.Default,
        };

        await (script is null ? new TelnetProtocolServer() : new TelnetProtocolServer(script)).ServeAsync(connection, context);

        return (connection, log);
    }

    private Task<(InMemoryConnection Connection, RecordingExchangeLog Log)> ServeAsync(TelnetScript? script, byte[][] chunks) =>
        ServeAsync(script, chunks.Select(chunk => new ReadOnlyMemory<byte>(chunk)));

    private sealed class RecordingPublisher : ISurlEventPublisher
    {
        public List<StoreChangedEvent> Changes { get; } = [];

        public bool IsPublishingBytes => false;

        public void Publish(SurlEvent surlEvent) => Changes.Add((StoreChangedEvent)surlEvent);
    }
}
