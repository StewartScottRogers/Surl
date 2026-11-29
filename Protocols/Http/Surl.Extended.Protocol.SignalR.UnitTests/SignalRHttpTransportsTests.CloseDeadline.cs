using System.Text;
using Surl.Protocol.Abstractions;

namespace Surl.Extended.Protocol.SignalR;

/// <summary>
/// The one-second write deadline of a Server-Sent Events session ended for a limit, and of the farewell
/// (ADR-0006, section 5 and amendment 3; ADR-0119, amendment 2): it runs on the exchange's clock from the
/// violation, covers what is queued ahead of the end, the hub Close and, for a limit's end, the response's
/// last chunk and the completion of writes, and past it the connection is neither kept nor aborted.
/// </summary>
public sealed partial class SignalRHttpTransportsTests
{
    private const string LimitMissedNote = "The event stream's end was not written within the limit's 1-second write deadline; the connection is closed without waiting for it.";

    private const string ResponseEndMissedNote = "The end of the 200 response was not written by its write deadline; the connection is closed without waiting for it.";

    private const string EventStreamFarewellMissedNote = "The farewell was not written within its 1-second deadline, or shutdown cut it short; the connection is closed without it.";

    private const string ProtocolErrorCloseEvent = "data: {\"type\":7,\"error\":\"Connection closed with an error.\"}\u001e\r\n\r\n";

    private const string FarewellEvent = "data: {\"type\":7}\u001e\r\n\r\n";

    private const string LastChunk = "0\r\n\r\n";

    private static readonly TimeSpan AlmostOneSecond = TimeSpan.FromMilliseconds(999);

    private static readonly TimeSpan OneMillisecond = TimeSpan.FromMilliseconds(1);

    [TestMethod]
    [DataRow(false, DisplayName = "the write gives up when cancelled")]
    [DataRow(true, DisplayName = "the write never completes")]
    public async Task AnswerAsync_ServerSentEventsMessagePastMaxMessageAndWriteStalls_EndsOneSecondLater(bool ignoresCancellation)
    {
        var harness = SmallMessageHarness();
        var stalled = await OpenHandshakenStreamAsync(harness, harness.Context());
        stalled.Connection.HoldWrites(ignoresCancellation);
        var violatedAt = harness.Clock.GetUtcNow();

        var posted = await PostRecordPastMaxMessageAsync(harness, stalled.Id);

        Assert.StartsWith("HTTP/1.1 404 Not Found\r\n", posted);
        await AssertStreamEndsAtTheDeadlineAsync(harness, stalled, violatedAt, LimitMissedNote);
        Assert.Contains("SignalR connection ended: a hub record is past --max-message.", harness.Log.Notes);
    }

    [TestMethod]
    public async Task AnswerAsync_ServerSentEventsHandshakeTimeoutWhileTheResponseStalls_EndsOneSecondLaterWithNoLastChunk()
    {
        var harness = new SignalRServerHarness();
        var stalled = await OpenStreamAsync(harness, harness.Context());
        stalled.Connection.HoldWrites(ignoresCancellation: true);
        var posting = harness.SendRawAsync(Post(stalled.Id, SignalRHubClient.HandshakeRequest));
        await stalled.Connection.WaitForAHeldWriteAsync();

        await harness.Clock.AdvanceWhenWaitingAsync(ExchangeLimits.Default.HeadTimeout);

        await AssertStreamEndsAtTheDeadlineAsync(harness, stalled, harness.Clock.GetUtcNow(), LimitMissedNote);
        await posting.WaitAsync(WaitLimit);
    }

    [TestMethod]
    public async Task AnswerAsync_ServerSentEventsLimitCloseWrittenInTime_SendsTheHubCloseAndTheLastChunk()
    {
        var harness = SmallMessageHarness();
        var stream = await OpenHandshakenStreamAsync(harness, harness.Context());

        await PostRecordPastMaxMessageAsync(harness, stream.Id);
        stream.Connection.HalfClose();
        await stream.Serving.WaitAsync(WaitLimit);

        Assert.EndsWith(
            "\r\n\r\n" + Chunk(":\r\n\r\n") + Chunk("data: {}\u001e\r\n\r\n") + Chunk(ProtocolErrorCloseEvent) + LastChunk,
            stream.WrittenText);
        Assert.IsTrue(stream.Connection.WritesCompleted);
        Assert.DoesNotContain(LimitMissedNote, harness.Log.Notes);
    }

    [TestMethod]
    [DataRow(false, DisplayName = "the write gives up when cancelled")]
    [DataRow(true, DisplayName = "the write never completes")]
    public async Task AnswerAsync_ServerSentEventsLimitCloseWrittenAndTheLastChunkStalls_EndsOneSecondAfterTheViolation(bool ignoresCancellation)
    {
        var harness = SmallMessageHarness();
        var stalled = await OpenHandshakenStreamAsync(harness, harness.Context());
        stalled.Connection.HoldWrites();
        stalled.Connection.HoldWritesOf(Encoding.ASCII.GetBytes(LastChunk), ignoresCancellation);
        var violatedAt = harness.Clock.GetUtcNow();
        await PostRecordPastMaxMessageAsync(harness, stalled.Id);
        await stalled.Connection.WaitForAHeldWriteAsync();

        // The hub Close takes 400 ms; the last chunk has what is left of the second, not a second of its own.
        harness.Clock.Advance(TimeSpan.FromMilliseconds(400));
        stalled.Connection.ReleaseWrites();
        await stalled.Connection.WaitForAWriteOfTheHeldPieceAsync();
        await harness.Clock.WaitForTimerDueAtAsync(violatedAt + TimeSpan.FromSeconds(1));
        harness.Clock.Advance(TimeSpan.FromMilliseconds(599));
        Assert.IsFalse(stalled.Serving.IsCompleted);

        harness.Clock.Advance(OneMillisecond);

        await stalled.Serving.WaitAsync(WaitLimit);
        Assert.Contains(ResponseEndMissedNote, harness.Log.Notes);
        Assert.DoesNotContain(LimitMissedNote, harness.Log.Notes);
        Assert.DoesNotEndWith(LastChunk, stalled.WrittenText);
        Assert.IsFalse(stalled.Connection.WritesCompleted);
        Assert.IsFalse(stalled.Connection.Aborted);
        Assert.AreEqual(0, harness.Connections.Count);
    }

    [TestMethod]
    public async Task AnswerAsync_ServerSentEventsLimitCloseWrittenAndTheCompletionOfWritesStalls_EndsOneSecondAfterTheViolation()
    {
        var harness = SmallMessageHarness();
        var stalled = await OpenHandshakenStreamAsync(harness, harness.Context());
        stalled.Connection.HoldCompletion();
        var violatedAt = harness.Clock.GetUtcNow();

        await PostRecordPastMaxMessageAsync(harness, stalled.Id);

        await stalled.Connection.WaitForWrittenAsync(written => Encoding.UTF8.GetString(written).EndsWith(LastChunk, StringComparison.Ordinal));
        await harness.Clock.WaitForTimerDueAtAsync(violatedAt + TimeSpan.FromSeconds(1));
        harness.Clock.Advance(AlmostOneSecond);
        Assert.IsFalse(stalled.Serving.IsCompleted);
        harness.Clock.Advance(OneMillisecond);
        await stalled.Serving.WaitAsync(WaitLimit);
        Assert.Contains(ResponseEndMissedNote, harness.Log.Notes);
        Assert.IsFalse(stalled.Connection.Aborted);
    }

    [TestMethod]
    public async Task AnswerAsync_ServerSentEventsHandshakeTimeoutAndTheLastChunkStalls_EndsOneSecondLater()
    {
        var harness = new SignalRServerHarness();
        var stalled = await OpenStreamAsync(harness, harness.Context());
        stalled.Connection.HoldWritesOf(Encoding.ASCII.GetBytes(LastChunk), ignoresCancellation: true);

        await harness.Clock.AdvanceWhenWaitingAsync(ExchangeLimits.Default.HeadTimeout);
        await stalled.Connection.WaitForAWriteOfTheHeldPieceAsync();

        await AssertStreamEndsAtTheDeadlineAsync(harness, stalled, harness.Clock.GetUtcNow(), ResponseEndMissedNote);
    }

    [TestMethod]
    public async Task AnswerAsync_ServerSentEventsLimitCloseWrittenInTimeOnAKeptConnection_SendsTheSameBytesAndBoundsNoLaterRequest()
    {
        var harness = SmallMessageHarness();
        var stream = await OpenHandshakenStreamAsync(harness, harness.Context(), keepsConnection: true);

        await PostRecordPastMaxMessageAsync(harness, stream.Id);
        await stream.Connection.WaitForWrittenAsync(written => Encoding.UTF8.GetString(written).EndsWith(LastChunk, StringComparison.Ordinal));

        Assert.DoesNotContain("\r\nConnection: close\r\n", stream.WrittenText);
        Assert.EndsWith(
            "\r\n\r\n" + Chunk(":\r\n\r\n") + Chunk("data: {}\u001e\r\n\r\n") + Chunk(ProtocolErrorCloseEvent) + LastChunk,
            stream.WrittenText);
        stream.Connection.HoldWrites();
        stream.Connection.Send("GET /elsewhere HTTP/1.1\r\nHost: 127.0.0.1:5000\r\n\r\n"u8.ToArray());
        await stream.Connection.WaitForAHeldWriteAsync();
        harness.Clock.Advance(TimeSpan.FromSeconds(2));
        Assert.IsFalse(stream.Serving.IsCompleted);
        stream.Connection.ReleaseWrites();
        stream.Connection.HalfClose();
        await stream.Serving.WaitAsync(WaitLimit);
        Assert.Contains(LastChunk + "HTTP/1.1 ", stream.WrittenText);
        Assert.IsFalse(stream.Connection.WritesCompleted);
        Assert.DoesNotContain(ResponseEndMissedNote, harness.Log.Notes);
    }

    [TestMethod]
    public async Task AnswerAsync_ServerSentEventsExchangeCancelledWhileALimitCloseStalls_IsCancelledWithoutTheDeadlineNote()
    {
        var harness = SmallMessageHarness();
        using var cancellation = new CancellationTokenSource();
        var stalled = await OpenHandshakenStreamAsync(harness, harness.Context(cancellationToken: cancellation.Token));
        stalled.Connection.HoldWrites();
        await PostRecordPastMaxMessageAsync(harness, stalled.Id);
        await stalled.Connection.WaitForAHeldWriteAsync();

        await cancellation.CancelAsync();

        await Assert.ThrowsAsync<OperationCanceledException>(() => stalled.Serving.WaitAsync(WaitLimit));
        Assert.DoesNotContain(LimitMissedNote, harness.Log.Notes);
    }

    [TestMethod]
    public async Task AnswerAsync_ServerSentEventsCloseForNoLimitStalledPastOneSecond_StillWaitsForTheWrite()
    {
        var harness = new SignalRServerHarness();
        var stream = await OpenHandshakenStreamAsync(harness, harness.Context());
        stream.Connection.HoldWrites();
        await harness.SendRawAsync(Post(stream.Id, "not a message\u001e"));
        await stream.Connection.WaitForAHeldWriteAsync();

        harness.Clock.Advance(SignalRHubSession.EndWriteDeadline);

        Assert.IsFalse(stream.Serving.IsCompleted);
        stream.Connection.ReleaseWrites();
        stream.Connection.HalfClose();
        await stream.Serving.WaitAsync(WaitLimit);
        Assert.EndsWith(Chunk(ProtocolErrorCloseEvent) + LastChunk, stream.WrittenText);
        Assert.DoesNotContain(LimitMissedNote, harness.Log.Notes);
    }

    [TestMethod]
    [DataRow(false, DisplayName = "a limit cancels the exchange")]
    [DataRow(true, DisplayName = "shutdown cancels the exchange")]
    public async Task AnswerAsync_ServerSentEventsExchangeCancelled_WritesTheFarewellThoughTheTokenIsCancelled(bool isShutdown)
    {
        var harness = new SignalRServerHarness();
        using var cancellation = new CancellationTokenSource();
        using var shutdown = new CancellationTokenSource();
        var stream = await OpenHandshakenStreamAsync(harness, harness.Context(cancellationToken: cancellation.Token, shutdownToken: shutdown.Token));
        if (isShutdown)
        {
            await shutdown.CancelAsync();
        }

        await cancellation.CancelAsync();

        // The farewell is written; the last chunk, which rides the cancelled exchange's token, is not.
        await Assert.ThrowsAsync<OperationCanceledException>(() => stream.Serving.WaitAsync(WaitLimit));
        Assert.EndsWith(Chunk(FarewellEvent), stream.WrittenText);
        Assert.DoesNotContain(EventStreamFarewellMissedNote, harness.Log.Notes);
        Assert.AreEqual(0, harness.Connections.Count);
    }

    [TestMethod]
    public async Task AnswerAsync_ServerSentEventsFarewellWhoseWriteNeverCompletes_EndsAtItsDeadline()
    {
        var harness = new SignalRServerHarness();
        using var cancellation = new CancellationTokenSource();
        var stalled = await OpenHandshakenStreamAsync(harness, harness.Context(cancellationToken: cancellation.Token));
        stalled.Connection.HoldWrites(ignoresCancellation: true);
        var violatedAt = harness.Clock.GetUtcNow();

        await cancellation.CancelAsync();

        await AssertStreamEndsAtTheDeadlineAsync(harness, stalled, violatedAt, EventStreamFarewellMissedNote);
    }

    [TestMethod]
    public async Task AnswerAsync_ServerSentEventsShutdownDuringAStalledFarewellAtALimit_EndsAtOnce()
    {
        var harness = new SignalRServerHarness();
        using var cancellation = new CancellationTokenSource();
        using var shutdown = new CancellationTokenSource();
        var stalled = await OpenHandshakenStreamAsync(harness, harness.Context(cancellationToken: cancellation.Token, shutdownToken: shutdown.Token));
        stalled.Connection.HoldWrites(ignoresCancellation: true);
        await cancellation.CancelAsync();
        await stalled.Connection.WaitForAHeldWriteAsync();

        await shutdown.CancelAsync();

        await stalled.Serving.WaitAsync(WaitLimit);
        Assert.Contains(EventStreamFarewellMissedNote, harness.Log.Notes);
        Assert.IsFalse(stalled.Connection.Aborted);
    }

    private static SignalRServerHarness SmallMessageHarness() =>
        new() { DefaultLimits = ExchangeLimits.Default with { MaxMessageBytes = 64 } };

    // One chunk of the response (RFC 9112 section 7.1).
    private static string Chunk(string data) => $"{Encoding.UTF8.GetByteCount(data):x}\r\n{data}\r\n";

    // Two posts, each within --max-message, of one hub record past it.
    private static async Task<string> PostRecordPastMaxMessageAsync(SignalRServerHarness harness, string id)
    {
        Assert.StartsWith("HTTP/1.1 200 OK\r\n", await harness.SendRawAsync(Post(id, new string('a', 40))));

        return await harness.SendRawAsync(Post(id, new string('a', 40))).WaitAsync(WaitLimit);
    }

    // An event stream whose comment line has been written.
    private static async Task<ServedStream> OpenStreamAsync(SignalRServerHarness harness, ExchangeContext context, bool keepsConnection = false)
    {
        var id = Negotiate(harness);
        var connection = new UnitTestDuplexConnection();
        var connectionField = keepsConnection ? string.Empty : "Connection: close\r\n";
        connection.Send(Encoding.ASCII.GetBytes(
            $"GET /chat?id={id} HTTP/1.1\r\nHost: 127.0.0.1:5000\r\n{SignalRServerHarness.BearerField}\r\n{EventStreamField}\r\n{connectionField}\r\n"));
        var stream = new ServedStream(id, connection, harness.Server.ServeAsync(connection, context));
        await connection.WaitForWrittenAsync(written => Encoding.UTF8.GetString(written).EndsWith(Chunk(":\r\n\r\n"), StringComparison.Ordinal));

        return stream;
    }

    // An event stream past its handshake, whose session is waiting on its clock.
    private static async Task<ServedStream> OpenHandshakenStreamAsync(SignalRServerHarness harness, ExchangeContext context, bool keepsConnection = false)
    {
        var stream = await OpenStreamAsync(harness, context, keepsConnection);
        await harness.SendRawAsync(Post(stream.Id, SignalRHubClient.HandshakeRequest));
        await stream.Connection.WaitForWrittenAsync(written => Encoding.UTF8.GetString(written).EndsWith(Chunk("data: {}\u001e\r\n\r\n"), StringComparison.Ordinal));
        await harness.Clock.WaitForTimerDueAtAsync(harness.Clock.GetUtcNow() + SignalRHubSession.KeepAliveInterval);

        return stream;
    }

    // Still serving 999 ms after the violation; ended 1 ms later, with the note, no last chunk and no abort.
    private static async Task AssertStreamEndsAtTheDeadlineAsync(SignalRServerHarness harness, ServedStream stream, DateTimeOffset violatedAt, string note)
    {
        await harness.Clock.WaitForTimerDueAtAsync(violatedAt + TimeSpan.FromSeconds(1));
        harness.Clock.Advance(AlmostOneSecond);
        Assert.IsFalse(stream.Serving.IsCompleted);

        harness.Clock.Advance(OneMillisecond);

        await stream.Serving.WaitAsync(WaitLimit);
        Assert.Contains(note, harness.Log.Notes);
        Assert.DoesNotEndWith(LastChunk, stream.WrittenText);
        Assert.IsFalse(stream.Connection.WritesCompleted);
        Assert.IsFalse(stream.Connection.Aborted);
        Assert.AreEqual(0, harness.Connections.Count);
    }

    private sealed record ServedStream(string Id, UnitTestDuplexConnection Connection, Task Serving)
    {
        public string WrittenText => Encoding.UTF8.GetString(Connection.WrittenBytes);
    }
}
