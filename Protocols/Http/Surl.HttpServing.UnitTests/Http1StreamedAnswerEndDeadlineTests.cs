using Surl.HttpMessage;
using Surl.Protocol.Abstractions;
using static Surl.HttpServing.HttpServingHarness;

namespace Surl.HttpServing;

/// <summary>
/// A streamed body that names an <see cref="HttpAnswerBody.Streamed.EndWriteDueAt"/> instant has
/// what the writer sends after it - the last chunk (RFC 9112, section 7.1) and, when the connection
/// closes, the completion of writes - written by that instant on the exchange's clock, or the
/// connection is closed without an abort; written in time, it is sent as any other answer is.
/// </summary>
[TestClass]
public sealed class Http1StreamedAnswerEndDeadlineTests
{
    private const string KeepAliveRequest = "GET /a HTTP/1.1\r\nHost: example.test\r\n\r\n";

    private const string ClosingRequest = "GET /a HTTP/1.1\r\nHost: example.test\r\nConnection: close\r\n\r\n";

    private const string Http10Request = "GET /a HTTP/1.0\r\n\r\n";

    private const string EndMissedNote = "The end of the 200 response was not written by its write deadline; the connection is closed without waiting for it.";

    // The head, then the one chunk's size line, bytes and CRLF.
    private const int WritesBeforeTheLastChunk = 4;

    private static readonly TimeSpan TimeToTheEnd = TimeSpan.FromMilliseconds(600);

    public TestContext TestContext { get; set; } = null!;

    [TestMethod]
    [DataRow(KeepAliveRequest, WritesBeforeTheLastChunk, false, DisplayName = "the last chunk is never written")]
    [DataRow(KeepAliveRequest, WritesBeforeTheLastChunk, true, DisplayName = "the last chunk's write outlasts its token")]
    [DataRow(ClosingRequest, WritesBeforeTheLastChunk + 1, false, DisplayName = "the writes are never completed")]
    [DataRow(ClosingRequest, WritesBeforeTheLastChunk + 1, true, DisplayName = "the completion of writes outlasts its token")]
    [DataRow(Http10Request, 2, false, DisplayName = "the writes of an HTTP/1.0 answer are never completed")]
    public async Task ServeAsync_EndOfAStreamedAnswerNeverWritten_EndsTheExchangeAtItsInstantWithoutAbort(string request, int writesThatComplete, bool ignoresCancellation)
    {
        var clock = new ManualTimeProvider(Now);
        var log = new RecordingExchangeLog();
        var connection = new StalledWriteConnection(Ascii(request), writesThatComplete, ignoresCancellation);
        var serving = Server(OneChunk(Now + TimeToTheEnd), log, clock, TestContext.CancellationToken).ServeAsync(connection);
        await connection.Stalled;

        clock.Advance(TimeToTheEnd - TimeSpan.FromTicks(1));

        Assert.IsFalse(serving.IsCompleted);

        clock.Advance(TimeSpan.FromTicks(1));
        await serving.WaitAsync(TimeSpan.FromSeconds(10), TestContext.CancellationToken);

        Assert.IsFalse(connection.Aborted);
        Assert.Contains(EndMissedNote, log.Notes);
    }

    [TestMethod]
    [DataRow(0, DisplayName = "the instant is now")]
    [DataRow(-1, DisplayName = "the instant has passed")]
    public async Task ServeAsync_EndOfAStreamedAnswerAlreadyDue_WritesNothingOfItAndServesNoOtherRequest(int secondsFromNow)
    {
        var log = new RecordingExchangeLog();
        var connection = new InMemoryConnection([Ascii(KeepAliveRequest + KeepAliveRequest)]);
        var server = Server(OneChunk(Now + TimeSpan.FromSeconds(secondsFromNow)), log, new ManualTimeProvider(Now), TestContext.CancellationToken);

        await server.ServeAsync(connection);

        Assert.AreEqual("HTTP/1.1 200 OK\r\nTransfer-Encoding: chunked\r\n\r\n3\r\nabc\r\n", Latin1(connection.WrittenBytes));
        Assert.IsFalse(connection.WritesCompleted);
        Assert.Contains(EndMissedNote, log.Notes);
    }

    [TestMethod]
    public async Task ServeAsync_EndOfAStreamedAnswerWrittenInTime_SendsTheSameBytesAndDoesNotBoundTheNextRequest()
    {
        var clock = new ManualTimeProvider(Now);
        var log = new RecordingExchangeLog();
        var answers = 0;
        var handler = new UnitTestStreamedAnswerHandler(() =>
        {
            // The second request comes long after the first answer's instant, and names none of its own.
            if (++answers == 1)
            {
                return Now + TimeToTheEnd;
            }

            clock.Advance(TimeSpan.FromSeconds(2));

            return null;
        });
        var connection = new InMemoryConnection([Ascii(KeepAliveRequest + KeepAliveRequest)]);

        await Server(handler, log, clock, TestContext.CancellationToken).ServeAsync(connection);

        const string OneAnswer = "HTTP/1.1 200 OK\r\nTransfer-Encoding: chunked\r\n\r\n3\r\nabc\r\n0\r\n\r\n";
        Assert.AreEqual(OneAnswer + OneAnswer, Latin1(connection.WrittenBytes));
        Assert.IsFalse(connection.WritesCompleted, "The client closed the connection, not the server.");
        Assert.DoesNotContain(EndMissedNote, log.Notes);
    }

    [TestMethod]
    public async Task ServeAsync_EndOfAStreamedAnswerDueFurtherOffThanATimerWaits_IsWritten()
    {
        var log = new RecordingExchangeLog();
        var connection = new InMemoryConnection([Ascii(ClosingRequest)]);
        var server = Server(OneChunk(DateTimeOffset.MaxValue), log, new ManualTimeProvider(Now), TestContext.CancellationToken);

        await server.ServeAsync(connection);

        Assert.EndsWith("3\r\nabc\r\n0\r\n\r\n", Latin1(connection.WrittenBytes));
        Assert.IsTrue(connection.WritesCompleted);
        Assert.DoesNotContain(EndMissedNote, log.Notes);
    }

    [TestMethod]
    public async Task ServeAsync_ExchangeCancelledWhileTheEndOfAStreamedAnswerStalls_Throws()
    {
        using var exchange = CancellationTokenSource.CreateLinkedTokenSource(TestContext.CancellationToken);
        var log = new RecordingExchangeLog();
        var connection = new StalledWriteConnection(Ascii(KeepAliveRequest), WritesBeforeTheLastChunk);
        var serving = Server(OneChunk(Now + TimeToTheEnd), log, new ManualTimeProvider(Now), exchange.Token).ServeAsync(connection);
        await connection.Stalled;

        await exchange.CancelAsync();

        await Assert.ThrowsAsync<OperationCanceledException>(() => serving);
        Assert.DoesNotContain(EndMissedNote, log.Notes);
    }

    private static UnitTestStreamedAnswerHandler OneChunk(DateTimeOffset endWriteDueAt) => new(() => endWriteDueAt);

    private static Http1ConnectionServer Server(IHttpRequestHandler handler, RecordingExchangeLog log, TimeProvider clock, CancellationToken cancellationToken) =>
        new(handler, Context(log, clock, cancellationToken));

    // Answers 200 with the body "abc" streamed, asking endWriteDueAt for its instant once the body is produced.
    private sealed class UnitTestStreamedAnswerHandler(Func<DateTimeOffset?> endWriteDueAt) : IHttpRequestHandler
    {
        public Task<HttpAnswer> AnswerAsync(HttpRequest request, CancellationToken cancellationToken) => Task.FromResult(new HttpAnswer(
            HttpStatus.Ok,
            [],
            new HttpAnswerBody.Streamed((writeAsync, token) => writeAsync(Ascii("abc"), token).AsTask()) { EndWriteDueAt = endWriteDueAt },
            IsRefusal: false,
            LeavesRequestBodyUnread: false));
    }
}
