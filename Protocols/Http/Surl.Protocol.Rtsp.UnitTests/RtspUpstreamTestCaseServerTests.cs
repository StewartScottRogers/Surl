using System.Text;
using Surl.Protocol.Abstractions;

namespace Surl.Protocol.Rtsp;

/// <summary>
/// The requests are those upstream test cases 567, 568, 572 and 3100 at tag <c>curl-8_21_0</c> verify
/// curl sends; the choice of reply and when the connection closes follow upstream's <c>rtspd.c</c>.
/// </summary>
[TestClass]
public sealed class RtspUpstreamTestCaseServerTests
{
    private const string Options = "OPTIONS rtsp://127.0.0.1:18554/567 RTSP/1.0\r\nCSeq: 1\r\n\r\n";

    public TestContext TestContext { get; set; } = null!;

    [TestMethod]
    public async Task ServeAsync_Request_AnswersWithTheDataPartVerbatimAndRecordsIt()
    {
        var replies = Replies(("data", "RTSP/1.1234567 200 OK\nCSeq: 1\n\n"));

        var written = await ServeAsync(replies, Options);

        Assert.AreEqual("RTSP/1.1234567 200 OK\nCSeq: 1\n\n", written);
        Assert.AreEqual(Options, Latin1(replies.ReceivedBytes));
    }

    [TestMethod]
    public async Task ServeAsync_UriNumberOverTenThousand_ReadsEachBodyAndAnswersWithTheNumberedPart()
    {
        var announce = "ANNOUNCE rtsp://127.0.0.1:18554/5680001 RTSP/1.0\r\nCSeq: 1\r\nContent-Length: 4\r\n\r\nv=0\n";
        var describe = "DESCRIBE rtsp://127.0.0.1:18554/5680002 RTSP/1.0\r\nCSeq: 2\r\n\r\n";
        var replies = Replies(("data1", "one\n"), ("data2", "two\n"));

        var written = await ServeAsync(replies, announce + describe);

        Assert.AreEqual("one\ntwo\n", written);
        Assert.AreEqual(announce + describe, Latin1(replies.ReceivedBytes));
    }

    [TestMethod]
    public async Task ServeAsync_ReplyWithSwsbounce_AnswersTheNextRequestWithTheFollowingPartOnce()
    {
        var describe = "DESCRIBE rtsp://127.0.0.1:18554/3100 RTSP/1.0\r\nCSeq: 1\r\n\r\n";
        var replies = Replies(("data", "401 swsbounce\n"), ("data1", "200\n"));

        var written = await ServeAsync(replies, describe + describe + describe);

        Assert.AreEqual("401 swsbounce\n200\n401 swsbounce\n", written);
    }

    [TestMethod]
    [DataRow("RTSP/1.0 200 OK\nCurl-Private: swsclose\n\n")]
    [DataRow("")]
    public async Task ServeAsync_ReplyWithSwscloseOrNothing_ClosesAndReadsNoFurtherRequest(string reply)
    {
        var replies = Replies(("data", reply));
        var connection = new ScriptedConnection(ScriptedConnection.Immediately(Options), ScriptedConnection.Immediately(Options));

        await ServeAsync(replies, connection);

        Assert.AreEqual(reply, Latin1(connection.WrittenBytes));
        Assert.AreEqual(Options, Latin1(replies.ReceivedBytes));
    }

    [TestMethod]
    [DataRow("OPTIONS rtsp://127.0.0.1:18554/5670009 RTSP/1.0\r\nCSeq: 1\r\n\r\n")]
    [DataRow("OPTIONS * RTSP/1.0\r\nCSeq: 1\r\n\r\n")]
    [DataRow("OPTIONS rtsp://127.0.0.1:18554/567 HTTP/1.1\r\n\r\n")]
    public async Task ServeAsync_NoPartOrNoRtspHead_ClosesWithNoBytes(string request)
    {
        var written = await ServeAsync(Replies(("data1", "one\n")), request);

        Assert.AreEqual(string.Empty, written);
    }

    [TestMethod]
    public async Task ServeAsync_ClientClosesInsideABody_AnswersAndEnds()
    {
        var replies = Replies(("data", "ok\n"));

        var written = await ServeAsync(replies, "ANNOUNCE rtsp://h/568 RTSP/1.0\r\nCSeq: 1\r\nContent-Length: 9\r\n\r\nv=0");

        Assert.AreEqual("ok\n", written);
    }

    // rtspd's frame: "$", the channel, the 16-bit length size plus size_err, then size bytes of "$_1234\n\0Rsdf" repeated.
    [TestMethod]
    public async Task ServeAsync_RtpCommands_SendsThePartsFramesAfterItsReply()
    {
        var replies = new RtspUpstreamTestCaseReplies(
            Parts(("data", "reply\n")),
            [
                "Testnum 571", "# a comment", "",
                "rtp: part 0 channel 1 size 14",
                "rtp: part 2 channel 9 size 3",
                "rtp: part 0 channel 0 size 5 size_err -2",
                "rtp: part 0 channel 257 size 2 size_err 300",
            ]);

        var written = await ServeAsync(replies, Options.Replace("/567 ", "/0 ", StringComparison.Ordinal));

        Assert.AreEqual("reply\n$\u0001\0\u000e$_1234\n\0Rsdf$_$\0\0\u0003$_123$\u0001\u0001\u002e$_", written);
    }

    [TestMethod]
    public async Task ServeAsync_RtpCommandsForTheNumberedPart_FollowOnlyThatPartsReply()
    {
        var replies = new RtspUpstreamTestCaseReplies(Parts(("data1", "one\n"), ("data2", "two\n")), ["rtp: part 2 channel 0 size 1"]);
        var requests = "OPTIONS rtsp://h/5710001 RTSP/1.0\r\nCSeq: 1\r\n\r\nOPTIONS rtsp://h/5710002 RTSP/1.0\r\nCSeq: 2\r\n\r\n";

        var written = await ServeAsync(replies, requests);

        Assert.AreEqual("one\ntwo\n$\0\0\u0001$", written);
    }

    [TestMethod]
    public void Constructor_AServerCommandItDoesNotImplement_ThrowsNamingItsSkipReason()
    {
        var failure = Assert.ThrowsExactly<NotSupportedException>(() => new RtspUpstreamTestCaseReplies(Parts(), ["stream"]));

        StringAssert.Contains(failure.Message, "servercmd-unsupported:stream");
    }

    [TestMethod]
    [DataRow("rtp: part 1 channel 0")]
    [DataRow("rtp: part 1 channel 0 size many")]
    [DataRow("rtp: part 1 channel 0 size 99999999999")]
    [DataRow("rtp: port 1 channel 0 size 1")]
    [DataRow("rtp: part x channel 0 size 1")]
    [DataRow("rtp: part 1 canal 0 size 1")]
    [DataRow("rtp: part 1 channel x size 1")]
    [DataRow("rtp: part 1 channel 0 bytes 1")]
    [DataRow("rtp: part 1 channel 0 size 1 size_error 2")]
    [DataRow("rtp: part 1 channel 0 size 1 size_err x")]
    public void Constructor_AMalformedRtpLine_Throws(string line) =>
        Assert.ThrowsExactly<FormatException>(() => new RtspUpstreamTestCaseReplies(Parts(), [line]));

    [TestMethod]
    public void SupportedServerCommands_AreTestnumAndRtp() =>
        CollectionAssert.AreEquivalent(new[] { "Testnum", "rtp:" }, RtspUpstreamTestCaseReplies.SupportedServerCommands.ToArray());

    [TestMethod]
    public void Schemes_AreRtsp() =>
        CollectionAssert.AreEqual(new[] { "rtsp" }, new RtspUpstreamTestCaseServer(Replies()).Schemes.ToArray());

    [TestMethod]
    public void Constructors_NullArgument_Throw()
    {
        Assert.ThrowsExactly<ArgumentNullException>(() => new RtspUpstreamTestCaseServer(null!));
        Assert.ThrowsExactly<ArgumentNullException>(() => new RtspUpstreamTestCaseReplies(null!));
    }

    [TestMethod]
    public async Task ServeAsync_NullArgument_Throws()
    {
        var server = new RtspUpstreamTestCaseServer(Replies());
        var context = RtspServerHarness.Context(new RecordingExchangeLog(), TimeProvider.System, TestContext.CancellationToken);

        await Assert.ThrowsExactlyAsync<ArgumentNullException>(() => server.ServeAsync(null!, context));
        await Assert.ThrowsExactlyAsync<ArgumentNullException>(() => server.ServeAsync(new ScriptedConnection(), null!));
    }

    [TestMethod]
    public async Task RecordingConnection_EveryOtherMember_IsTheWrappedConnections()
    {
        var inner = new ScriptedConnection();
        await using var recording = new RtspUpstreamTestCaseRecordingConnection(inner, Replies());

        recording.Abort();

        Assert.AreSame(inner.LocalEndPoint, recording.LocalEndPoint);
        Assert.AreSame(inner.RemoteEndPoint, recording.RemoteEndPoint);
        Assert.IsNull(recording.TlsSession);
        await Assert.ThrowsExactlyAsync<NotSupportedException>(async () => await recording.UpgradeToTlsAsync(TestContext.CancellationToken));
    }

    private static RtspUpstreamTestCaseReplies Replies(params (string Name, string Bytes)[] parts) => new(Parts(parts));

    private static Dictionary<string, byte[]> Parts(params (string Name, string Bytes)[] parts) =>
        parts.ToDictionary(part => part.Name, part => Encoding.Latin1.GetBytes(part.Bytes), StringComparer.Ordinal);

    private static string Latin1(byte[] bytes) => Encoding.Latin1.GetString(bytes);

    private async Task<string> ServeAsync(RtspUpstreamTestCaseReplies replies, string requests)
    {
        var connection = new ScriptedConnection(ScriptedConnection.Immediately(requests));
        await ServeAsync(replies, connection);

        return Latin1(connection.WrittenBytes);
    }

    private Task ServeAsync(RtspUpstreamTestCaseReplies replies, ScriptedConnection connection) =>
        new RtspUpstreamTestCaseServer(replies).ServeAsync(
            connection, RtspServerHarness.Context(new RecordingExchangeLog(), TimeProvider.System, TestContext.CancellationToken));
}
