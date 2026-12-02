using System.Text;
using Surl.HttpMessage;
using Surl.HttpServing;
using Surl.Protocol.Abstractions;

namespace Surl.Extended.Protocol.SignalR;

/// <summary>
/// The one-second write deadline of the Long Polling answer that carries the hub Close of a session ended
/// for a limit (ADR-0006, section 5): it runs on the exchange's clock from the moment the answer's write
/// begins, and past it the connection is closed, never aborted. No other poll answer has it.
/// </summary>
public sealed partial class SignalRHttpTransportsTests
{
    private const string PollMissedNote = "The 200 was not written within its 1-second write deadline; the connection is closed without it.";

    private const string ProtocolErrorCloseRecord = "{\"type\":7,\"error\":\"Connection closed with an error.\"}\u001e";

    [TestMethod]
    public async Task AnswerAsync_LongPollingLimitClosePollWhoseWriteNeverCompletes_EndsOneSecondLaterWithoutAnAbort()
    {
        var harness = SmallMessageHarness();
        var poll = await OpenWaitingPollAsync(harness, harness.Context(), closes: false);
        poll.Connection.HoldWrites();
        await PostRecordPastMaxMessageAsync(harness, poll.Id);
        await poll.Connection.WaitForAHeldWriteAsync();

        harness.Clock.Advance(AlmostOneSecond);
        Assert.IsFalse(poll.Serving.IsCompleted);
        harness.Clock.Advance(OneMillisecond);

        await poll.Serving.WaitAsync(WaitLimit);
        Assert.Contains(PollMissedNote, harness.Log.Notes);
        Assert.IsEmpty(poll.Connection.WrittenBytes);
        Assert.IsFalse(poll.Connection.WritesCompleted);
        Assert.IsFalse(poll.Connection.Aborted);
    }

    [TestMethod]
    public async Task AnswerAsync_LongPollingLimitClosePollWrittenInTime_SendsTheSameBytesAsWithoutADeadline()
    {
        var harness = SmallMessageHarness();
        var poll = await OpenWaitingPollAsync(harness, harness.Context(), closes: true);

        await PostRecordPastMaxMessageAsync(harness, poll.Id);
        poll.Connection.HalfClose();
        await poll.Serving.WaitAsync(WaitLimit);

        Assert.AreEqual(
            "HTTP/1.1 200 OK\r\nDate: " + SignalRServerHarness.NowHttpDate
            + $"\r\nContent-Length: {ProtocolErrorCloseRecord.Length}\r\nContent-Type: application/octet-stream\r\nConnection: close\r\n\r\n"
            + ProtocolErrorCloseRecord,
            poll.WrittenText);
        Assert.IsTrue(poll.Connection.WritesCompleted);
        Assert.DoesNotContain(PollMissedNote, harness.Log.Notes);
    }

    [TestMethod]
    public async Task AnswerAsync_LongPollingCloseForNoLimitStalledPastOneSecond_StillWaitsForTheWrite()
    {
        var harness = new SignalRServerHarness();
        var poll = await OpenWaitingPollAsync(harness, harness.Context(), closes: true);
        poll.Connection.HoldWrites();
        await harness.SendRawAsync(Post(poll.Id, "not a message\u001e"));
        await poll.Connection.WaitForAHeldWriteAsync();

        harness.Clock.Advance(SignalRHubSession.EndWriteDeadline);

        Assert.IsFalse(poll.Serving.IsCompleted);
        poll.Connection.ReleaseWrites();
        poll.Connection.HalfClose();
        await poll.Serving.WaitAsync(WaitLimit);
        Assert.EndsWith(ProtocolErrorCloseRecord, poll.WrittenText);
        Assert.DoesNotContain(PollMissedNote, harness.Log.Notes);
    }

    [TestMethod]
    public async Task AnswerAsync_LongPollingShutdownWhileAPollWaits_WritesNoFarewellToIt()
    {
        var harness = new SignalRServerHarness();
        using var shutdown = new CancellationTokenSource();
        var context = harness.Context(cancellationToken: shutdown.Token, shutdownToken: shutdown.Token);
        var poll = await OpenWaitingPollAsync(harness, context, closes: true);

        await shutdown.CancelAsync();

        await Assert.ThrowsAsync<OperationCanceledException>(() => poll.Serving.WaitAsync(WaitLimit));
        Assert.IsEmpty(poll.Connection.WrittenBytes);
        await WaitForCountAsync(harness, 0);
    }

    [TestMethod]
    public async Task AnswerAsync_LongPollingSessionEndedForMaxMessageWithNoPollWaiting_AnswersTheNextPollNotFound()
    {
        var harness = SmallMessageHarness();
        var id = Negotiate(harness);
        var target = "/chat?id=" + id;
        await harness.SendAsync("GET", target, SignalRServerHarness.BearerField);
        await harness.SendRawAsync(Post(id, SignalRHubClient.HandshakeRequest));
        await harness.SendAsync("GET", target, SignalRServerHarness.BearerField);

        await PostRecordPastMaxMessageAsync(harness, id);
        await WaitForCountAsync(harness, 0);
        var poll = await harness.SendAsync("GET", target, SignalRServerHarness.BearerField);

        Assert.StartsWith("HTTP/1.1 404 Not Found\r\n", poll);
        Assert.DoesNotContain(ProtocolErrorCloseRecord, poll);
    }

    [TestMethod]
    [DataRow("records", false, DisplayName = "records and no end")]
    [DataRow("limit", true, DisplayName = "a limit's hub Close")]
    [DataRow("error", false, DisplayName = "a hub Close for no limit")]
    [DataRow("farewell", false, DisplayName = "the farewell's hub Close")]
    [DataRow("limit without a hub Close", false, DisplayName = "a limit's end with no hub Close")]
    public async Task AnswerAsync_LongPollingPoll_AsksForAWriteDeadlineOnlyWithALimitsHubClose(string queued, bool asks)
    {
        var harness = new SignalRServerHarness();
        var posts = TakeUpWithoutASession(harness, out var id);
        using var transport = new SignalRLongPollingTransport(posts, harness.Clock);
        harness.Connections.FindTakenUp(id, string.Empty, out var hubConnection);
        hubConnection!.HttpTransport = new SignalRHttpTransportState(posts, transport);
        await QueueAsync(transport, queued);
        var answerer = new SignalRRequestAnswerer(
            SignalRHubPath.FromListenPath("/chat"), harness.Connections, harness.Policy.StartHttpConnection(null), harness.Context());
        var request = new HttpRequest(
            "GET", "/chat?id=" + id, "h", [new("Authorization", "Bearer " + UnitTestBearerAuthenticationPolicy.Token)], new UnitTestPostBody(true, HttpRequestBodyDiscardOutcome.Discarded, []));

        var answer = await answerer.AnswerAsync(request, CancellationToken.None);

        Assert.AreEqual(asks, answer.AsksForWriteDeadline);
        Assert.IsFalse(answer.IsRefusal);
    }

    private static Task QueueAsync(SignalRLongPollingTransport transport, string queued)
    {
        if (queued == "records")
        {
            return transport.TryWriteRecordAsync([1], false, CancellationToken.None);
        }

        var limit = SignalRSessionEnd.HubProtocolError("a test").AtLimit();
        var (end, hubClose) = queued switch
        {
            "limit" => (limit, new byte[] { 7 }),
            "error" => (SignalRSessionEnd.HubProtocolError("a test"), new byte[] { 7 }),
            "farewell" => (SignalRSessionEnd.Farewell("a test"), new byte[] { 7 }),
            _ => (limit, null),
        };

        return transport.WriteEndAsync(end, hubClose, false, CancellationToken.None, CancellationToken.None);
    }

    // A Long Polling session past its handshake, and a poll of it that is waiting for a record, on a
    // connection of its own that asks to be closed after its answer when closes is true.
    private static async Task<ServedStream> OpenWaitingPollAsync(SignalRServerHarness harness, ExchangeContext context, bool closes)
    {
        var id = Negotiate(harness);
        var target = "/chat?id=" + id;
        var first = new InMemoryConnection([Encoding.ASCII.GetBytes(
            $"GET {target} HTTP/1.1\r\nHost: 127.0.0.1:5000\r\n{SignalRServerHarness.BearerField}\r\nConnection: close\r\n\r\n")]);
        await harness.Server.ServeAsync(first, context);
        await harness.SendRawAsync(Post(id, SignalRHubClient.HandshakeRequest));
        await harness.SendAsync("GET", target, SignalRServerHarness.BearerField);

        var connection = new UnitTestDuplexConnection();
        var connectionField = closes ? "Connection: close\r\n" : string.Empty;
        connection.Send(Encoding.ASCII.GetBytes(
            $"GET {target} HTTP/1.1\r\nHost: 127.0.0.1:5000\r\n{SignalRServerHarness.BearerField}\r\n{connectionField}\r\n"));
        var serving = harness.Server.ServeAsync(connection, context);
        await harness.Clock.WaitForTimerDueAtAsync(harness.Clock.GetUtcNow() + SignalRLongPollingTransport.PollTimeout);

        return new ServedStream(id, connection, serving);
    }
}
