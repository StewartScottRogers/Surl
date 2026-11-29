using System.Net;
using Surl.Http2;
using Surl.HttpMessage;
using Surl.HttpServing;
using Surl.Protocol.Abstractions;
using static Surl.Extended.Protocol.DnsQuery.DnsHttp2TestFrames;

namespace Surl.Extended.Protocol.DnsQuery;

/// <summary>
/// The write deadline of the <c>413</c> to a query past its length limit (ADR-0006, section 5 and
/// amendment 7): on an HTTP/2 stream it is given up on one second on the exchange's clock after it
/// is written, and the connection closes without an abort. That <c>413</c> has no body, so it
/// sends no <c>DATA</c> and waits for no flow-control window.
/// </summary>
public sealed partial class DnsOverHttpsHandlerTests
{
    // The server's SETTINGS and its acknowledgement of the client's.
    private const int OpeningWrites = 2;

    private const uint NoError = 0x0;

    private const string DeadlineNote =
        "Stream 1: the 413 was not written within its 1-second write deadline; the connection is closed without it.";

    private static readonly TimeSpan JustBeforeTheDeadline = TimeSpan.FromMilliseconds(999);

    [TestMethod]
    public async Task ServeStreamAsync_PostAnnouncingABodyPast65535Bytes_Answers413AndResetsTheStreamNoError()
    {
        var written = await ServeHttp2Async(OversizedPost());

        var (fields, body, ended, resetCode) = Response(written, 1);
        Assert.AreEqual($":status: 413\ndate: {Date}\nserver: surl\ncontent-length: 0", Text(fields));
        Assert.IsEmpty(body);
        Assert.IsTrue(ended);
        Assert.AreEqual(NoError, resetCode);
    }

    [TestMethod]
    public async Task ServeStreamAsync_413NotWrittenInOneSecond_EndsTheExchangeWithANoteAndNoAbort()
    {
        var clock = new ManualTimeProvider();
        var log = new RecordingExchangeLog();
        var context = Context("https") with { TimeProvider = clock, Log = log };
        var connection = new DnsStalledWriteConnection([.. Start, .. OversizedPost()], OpeningWrites);

        await AssertEndsAfterOneSecondAsync(new DnsOverHttpsHandler(Zone(), context), context, connection, clock);

        Assert.Contains(DeadlineNote, log.Notes);
        Assert.IsEmpty(Response(connection.WrittenBytes, 1).Fields);
        Assert.IsFalse(connection.Aborted);
    }

    // The 413's HEADERS are written; the RST_STREAM NO_ERROR of the request still arriving stalls.
    [TestMethod]
    public async Task ServeStreamAsync_ResetAfterThe413NotWrittenInOneSecond_IsInsideTheSameSecond()
    {
        var clock = new ManualTimeProvider();
        var log = new RecordingExchangeLog();
        var context = Context("https") with { TimeProvider = clock, Log = log };
        var connection = new DnsStalledWriteConnection([.. Start, .. OversizedPost()], OpeningWrites + 1);

        await AssertEndsAfterOneSecondAsync(new DnsOverHttpsHandler(Zone(), context), context, connection, clock);

        Assert.Contains(DeadlineNote, log.Notes);
        var (fields, _, _, resetCode) = Response(connection.WrittenBytes, 1);
        Assert.AreEqual(":status: 413", Text(fields.Take(1).ToArray()));
        Assert.IsNull(resetCode);
        Assert.IsFalse(connection.Aborted);
    }

    [TestMethod]
    public async Task ServeStreamAsync_413OfAHandlerWithNoExchangeNotWrittenInOneSecond_EndsTheExchange()
    {
        var clock = new ManualTimeProvider();
        var context = Context("https") with { TimeProvider = clock };
        var connection = new DnsStalledWriteConnection([.. Start, .. OversizedPost()], OpeningWrites);

        await AssertEndsAfterOneSecondAsync(Handler(), context, connection, clock);

        Assert.IsFalse(connection.Aborted);
    }

    [TestMethod]
    public async Task AnswerAsync_PostAnnouncingABodyPast65535Bytes_AsksForAWriteDeadline()
    {
        var answer = await AnswerPostOfAsync(new PieceBody(announcedLength: 65536, []));

        Assert.AreEqual(413, answer.Status.Code);
        Assert.IsTrue(answer.AsksForWriteDeadline);
    }

    [TestMethod]
    public async Task AnswerAsync_PostWhoseUnannouncedBodyPasses65535Bytes_AsksForAWriteDeadline()
    {
        var answer = await AnswerPostOfAsync(new PieceBody(announcedLength: null, new byte[65536]));

        Assert.AreEqual(413, answer.Status.Code);
        Assert.IsTrue(answer.AsksForWriteDeadline);
    }

    [TestMethod]
    public async Task AnswerAsync_PostWithAnUnreadableBody_AsksForNoWriteDeadline()
    {
        var answer = await AnswerPostOfAsync(new UnreadableBody());

        Assert.IsFalse(answer.AsksForWriteDeadline);
    }

    private Task<HttpAnswer> AnswerPostOfAsync(IHttpRequestBody body) =>
        Handler().AnswerAsync(
            new HttpRequest("POST", "/dns-query", "a", [new("Content-Type", "application/dns-message")], body),
            TestContext.CancellationToken);

    // A POST announcing one byte more than a query may have, its body still to arrive.
    private static byte[] OversizedPost() =>
        new DnsHttp2TestFrames().Request(1, "POST", "/dns-query", endStream: false, ("content-type", "application/dns-message"), ("content-length", "65536"));

    private async Task AssertEndsAfterOneSecondAsync(IHttp2StreamHandler handler, ExchangeContext context, DnsStalledWriteConnection connection, ManualTimeProvider clock)
    {
        var serving = new Http2ConnectionServer(handler, context, connection).ServeAsync();
        await connection.Stalled.WaitAsync(TestContext.CancellationToken);

        clock.Advance(JustBeforeTheDeadline);
        Assert.IsFalse(serving.IsCompleted);

        clock.Advance(Http2ConnectionServer.FarewellWriteDeadline - JustBeforeTheDeadline);

        await serving.WaitAsync(TimeSpan.FromSeconds(10), TestContext.CancellationToken);
    }

    // A body that is read whole as the one piece given, whatever it announced.
    private sealed class PieceBody(long? announcedLength, byte[] piece) : IHttpRequestBody
    {
        public bool IsAnnounced => true;

        public long? AnnouncedLength => announcedLength;

        public bool IsReadable => true;

        public Task<HttpRequestBodyDiscardOutcome> DiscardAsync(System.Security.Cryptography.IncrementalHash? bodyHash, CancellationToken cancellationToken) =>
            throw new NotSupportedException();

        public async Task<HttpRequestBodyDiscardOutcome> CopyToAsync(Stream destination, CancellationToken cancellationToken)
        {
            await destination.WriteAsync(piece, cancellationToken);

            return HttpRequestBodyDiscardOutcome.Discarded;
        }
    }
}
