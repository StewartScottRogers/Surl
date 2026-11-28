using Surl.HttpMessage;
using Surl.Protocol.Abstractions;
using static Surl.HttpServing.HttpServingHarness;

namespace Surl.HttpServing;

/// <summary>
/// An answer that is no refusal and sets <see cref="HttpAnswer.AsksForWriteDeadline"/> is written
/// within ADR-0006 section 5's one second on the exchange's clock, or the connection is closed
/// without an abort; written in time, it is sent as any other answer is (RFC 9112, section 9.3).
/// </summary>
[TestClass]
public sealed class Http1AnswerWriteDeadlineTests
{
    private const string KeepAliveRequest = "GET /a HTTP/1.1\r\nHost: example.test\r\n\r\n";

    private const string ClosingRequest = "GET /a HTTP/1.1\r\nHost: example.test\r\nConnection: close\r\n\r\n";

    private const string DeadlinePassedNote = "The 413 was not written within its 1-second write deadline; the connection is closed without it.";

    private static readonly HttpStatus ContentTooLarge = new(413, "Content Too Large");

    public TestContext TestContext { get; set; } = null!;

    [TestMethod]
    [DataRow(KeepAliveRequest, 0, DisplayName = "the head is never written")]
    [DataRow(KeepAliveRequest, 1, DisplayName = "the body is never written")]
    [DataRow(ClosingRequest, 2, DisplayName = "the writes of a closing answer are never completed")]
    public async Task ServeAsync_AnswerAskingForAWriteDeadlineNeverWritten_EndsTheExchangeAtOneSecondWithoutAbort(string request, int writesThatComplete)
    {
        await AssertEndsAtTheDeadlineAsync(new HttpAnswerBody.Bytes(Ascii("big")), request, writesThatComplete);
    }

    [TestMethod]
    public async Task ServeAsync_StreamedAnswerAskingForAWriteDeadlineNeverWritten_EndsTheExchangeAtOneSecondWithoutAbort()
    {
        var body = new HttpAnswerBody.Streamed((writeAsync, cancellationToken) => writeAsync(Ascii("big"), cancellationToken).AsTask());

        await AssertEndsAtTheDeadlineAsync(body, KeepAliveRequest, writesThatComplete: 1);
    }

    [TestMethod]
    [DataRow(false, DisplayName = "without the opt-in")]
    [DataRow(true, DisplayName = "with the opt-in")]
    public async Task ServeAsync_AnswerWrittenInTime_SendsTheSameBytesAndServesASecondRequest(bool asksForWriteDeadline)
    {
        var log = new RecordingExchangeLog();
        var handler = new UnitTestFixedAnswerHandler(Answer(new HttpAnswerBody.Bytes(Ascii("big")), asksForWriteDeadline));
        var connection = new InMemoryConnection([Ascii(KeepAliveRequest + KeepAliveRequest)]);

        await Server(handler, log, new ManualTimeProvider(Now), TestContext.CancellationToken).ServeAsync(connection);

        const string OneAnswer = "HTTP/1.1 413 Content Too Large\r\nContent-Length: 3\r\n\r\nbig";
        Assert.AreEqual(OneAnswer + OneAnswer, Latin1(connection.WrittenBytes));
        Assert.AreEqual(2, handler.AnswerCount);
        Assert.IsFalse(connection.WritesCompleted, "The client closed the connection, not the server.");
        Assert.DoesNotContain(DeadlinePassedNote, log.Notes);
    }

    [TestMethod]
    public async Task ServeAsync_ClosingAnswerAskingForAWriteDeadlineWrittenInTime_HalfCloses()
    {
        var handler = new UnitTestFixedAnswerHandler(Answer(new HttpAnswerBody.Bytes(Ascii("big")), asksForWriteDeadline: true));
        var connection = new InMemoryConnection([Ascii(ClosingRequest)]);

        await Server(handler, new RecordingExchangeLog(), new ManualTimeProvider(Now), TestContext.CancellationToken).ServeAsync(connection);

        Assert.AreEqual("HTTP/1.1 413 Content Too Large\r\nContent-Length: 3\r\nConnection: close\r\n\r\nbig", Latin1(connection.WrittenBytes));
        Assert.IsTrue(connection.WritesCompleted);
    }

    [TestMethod]
    public async Task ServeAsync_ExchangeCancelledWhileAnAnswerAskingForAWriteDeadlineStalls_Throws()
    {
        using var exchange = CancellationTokenSource.CreateLinkedTokenSource(TestContext.CancellationToken);
        var log = new RecordingExchangeLog();
        var handler = new UnitTestFixedAnswerHandler(Answer(new HttpAnswerBody.Bytes(Ascii("big")), asksForWriteDeadline: true));
        var connection = new StalledWriteConnection(Ascii(KeepAliveRequest), writesThatComplete: 0);
        var serving = Server(handler, log, new ManualTimeProvider(Now), exchange.Token).ServeAsync(connection);
        await connection.Stalled;

        await exchange.CancelAsync();

        await Assert.ThrowsAsync<OperationCanceledException>(() => serving);
        Assert.DoesNotContain(DeadlinePassedNote, log.Notes);
    }

    [TestMethod]
    public async Task ServeAsync_StreamedBodyCancelledByItsOwnProducerBeforeTheDeadline_IsNotReportedAsTheDeadline()
    {
        var log = new RecordingExchangeLog();
        var body = new HttpAnswerBody.Streamed((_, _) => Task.FromException(new OperationCanceledException("The producer gave up.")));
        var handler = new UnitTestFixedAnswerHandler(Answer(body, asksForWriteDeadline: true));
        var connection = new InMemoryConnection([Ascii(KeepAliveRequest)]);
        var server = Server(handler, log, new ManualTimeProvider(Now), TestContext.CancellationToken);

        await Assert.ThrowsAsync<OperationCanceledException>(() => server.ServeAsync(connection));

        Assert.DoesNotContain(DeadlinePassedNote, log.Notes);
    }

    private async Task AssertEndsAtTheDeadlineAsync(HttpAnswerBody body, string request, int writesThatComplete)
    {
        var clock = new ManualTimeProvider(Now);
        var log = new RecordingExchangeLog();
        var handler = new UnitTestFixedAnswerHandler(Answer(body, asksForWriteDeadline: true));
        var connection = new StalledWriteConnection(Ascii(request), writesThatComplete);
        var serving = Server(handler, log, clock, TestContext.CancellationToken).ServeAsync(connection);
        var writeToken = await connection.Stalled;

        clock.Advance(TimeSpan.FromSeconds(1) - TimeSpan.FromTicks(1));

        Assert.IsFalse(writeToken.IsCancellationRequested, "The write still has time left.");
        Assert.IsFalse(serving.IsCompleted);

        clock.Advance(TimeSpan.FromTicks(1));
        await serving.WaitAsync(TimeSpan.FromSeconds(10), TestContext.CancellationToken);

        Assert.IsFalse(connection.Aborted);
        Assert.Contains(DeadlinePassedNote, log.Notes);
    }

    private static HttpAnswer Answer(HttpAnswerBody body, bool asksForWriteDeadline) => new(
        ContentTooLarge,
        body is HttpAnswerBody.Bytes ? [new("Content-Length", "3")] : [],
        body,
        IsRefusal: false,
        LeavesRequestBodyUnread: false,
        AsksForWriteDeadline: asksForWriteDeadline);

    private static Http1ConnectionServer Server(IHttpRequestHandler handler, RecordingExchangeLog log, TimeProvider clock, CancellationToken cancellationToken) =>
        new(handler, Context(log, clock, cancellationToken));

    private sealed class UnitTestFixedAnswerHandler(HttpAnswer answer) : IHttpRequestHandler
    {
        public int AnswerCount { get; private set; }

        public Task<HttpAnswer> AnswerAsync(HttpRequest request, CancellationToken cancellationToken)
        {
            AnswerCount++;

            return Task.FromResult(answer);
        }
    }
}
