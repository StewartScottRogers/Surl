using Surl.HttpMessage;
using Surl.Protocol.Abstractions;
using static Surl.HttpServing.HttpServingHarness;

namespace Surl.HttpServing;

/// <summary>
/// <see cref="Http1AnswerWriter"/> turns an <see cref="HttpAnswer"/> into HTTP/1.x bytes; the
/// recorded fixtures in the server's own tests pin every answer the server gives today, and
/// these pin the body the answerer does not give yet.
/// </summary>
[TestClass]
public sealed class Http1AnswerWriterTests
{
    public TestContext TestContext { get; set; } = null!;

    [TestMethod]
    public async Task WriteAsync_BytesBody_WritesTheHeadThenTheBytesAndKeepsAnHttp11ConnectionOpen()
    {
        var connection = new InMemoryConnection([]);
        var answer = new HttpAnswer(
            HttpStatus.Ok,
            [new("Content-Length", "3")],
            new HttpAnswerBody.Bytes(Ascii("abc")),
            IsRefusal: false,
            LeavesRequestBodyUnread: false);

        var keepsConnectionOpen = await Writer(connection).WriteAsync(answer, new HttpRequestHead("GET", "/", new Version(1, 1), [new HttpRequestField("Host", "a")]));

        Assert.IsTrue(keepsConnectionOpen);
        Assert.AreEqual("HTTP/1.1 200 OK\r\nContent-Length: 3\r\n\r\nabc", Latin1(connection.WrittenBytes));
    }

    private static readonly HttpInterimResponse UploadResumptionSupported =
        new(new HttpStatus(104, "Upload Resumption Supported"), [new("Upload-Draft-Interop-Version", "6")]);

    private static HttpAnswer AnswerWithInterim(IReadOnlyList<HttpInterimResponse>? interim) => new(
        HttpStatus.Ok,
        [new("Content-Length", "0")],
        HttpAnswerBody.None,
        IsRefusal: false,
        LeavesRequestBodyUnread: false,
        InterimResponses: interim);

    [TestMethod]
    public async Task WriteAsync_InterimResponses_AreWrittenInOrderBeforeTheFinalHead()
    {
        var connection = new InMemoryConnection([]);
        var answer = AnswerWithInterim([UploadResumptionSupported, new(HttpStatus.Continue, [])]);

        await Writer(connection).WriteAsync(answer, new HttpRequestHead("POST", "/", new Version(1, 1), [new HttpRequestField("Host", "a")]));

        Assert.AreEqual(
            "HTTP/1.1 104 Upload Resumption Supported\r\nUpload-Draft-Interop-Version: 6\r\n\r\nHTTP/1.1 100 Continue\r\n\r\nHTTP/1.1 200 OK\r\nContent-Length: 0\r\n\r\n",
            Latin1(connection.WrittenBytes));
    }

    // The -InterimResponse texts pinned upstream curl 8.21.0 completed an exchange against (Surl.Conformance.UnitTests
    // Fixtures/README.md, http1-interim-104 and http1-interim-103-104; BL-2824).
    private const string RecordedInterim104 =
        "HTTP/1.1 104 Upload Resumption Supported\r\nUpload-Draft-Interop-Version: 6\r\n\r\n";

    private const string RecordedInterim103 = "HTTP/1.1 103 Early Hints\r\nLink: </style.css>; rel=preload\r\n\r\n";

    private const string RecordedFinalHead = "HTTP/1.1 200 OK\r\nContent-Length: 5\r\n\r\n";

    private static HttpAnswer RecordedFinalAnswer(IReadOnlyList<HttpInterimResponse> interim) => new(
        HttpStatus.Ok,
        [new("Content-Length", "5")],
        new HttpAnswerBody.Bytes(Ascii("hello")),
        IsRefusal: false,
        LeavesRequestBodyUnread: false,
        InterimResponses: interim);

    [TestMethod]
    public async Task WriteAsync_OneInterimResponse_WritesTheBytesUpstreamCurlWasRecordedReading()
    {
        var connection = new InMemoryConnection([]);

        await Writer(connection).WriteAsync(RecordedFinalAnswer([UploadResumptionSupported]), new HttpRequestHead("GET", "/", new Version(1, 1), [new HttpRequestField("Host", "a")]));

        Assert.AreEqual(RecordedInterim104 + RecordedFinalHead + "hello", Latin1(connection.WrittenBytes));
    }

    [TestMethod]
    public async Task WriteAsync_TwoInterimResponses_WritesTheBytesUpstreamCurlWasRecordedReading()
    {
        var connection = new InMemoryConnection([]);
        var earlyHints = new HttpInterimResponse(new HttpStatus(103, "Early Hints"), [new("Link", "</style.css>; rel=preload")]);

        await Writer(connection).WriteAsync(RecordedFinalAnswer([earlyHints, UploadResumptionSupported]), new HttpRequestHead("GET", "/", new Version(1, 1), [new HttpRequestField("Host", "a")]));

        Assert.AreEqual(RecordedInterim103 + RecordedInterim104 + RecordedFinalHead + "hello", Latin1(connection.WrittenBytes));
    }

    [TestMethod]
    public async Task WriteAsync_InterimResponsesToAnHttp10Request_AreNotWritten()
    {
        var connection = new InMemoryConnection([]);

        await Writer(connection).WriteAsync(AnswerWithInterim([UploadResumptionSupported]), new HttpRequestHead("GET", "/", new Version(1, 0), []));

        Assert.StartsWith("HTTP/1.1 200 OK\r\n", Latin1(connection.WrittenBytes));
    }

    [TestMethod]
    public async Task WriteAsync_NullInterimResponses_WritesOnlyTheFinalHead()
    {
        var connection = new InMemoryConnection([]);

        await Writer(connection).WriteAsync(AnswerWithInterim(null), new HttpRequestHead("GET", "/", new Version(1, 1), [new HttpRequestField("Host", "a")]));

        Assert.StartsWith("HTTP/1.1 200 OK\r\n", Latin1(connection.WrittenBytes));
    }

    [TestMethod]
    public async Task WriteAsync_AnswerThatDropsTheExchange_AbortsTheConnectionWritingNothing()
    {
        var connection = new InMemoryConnection([]);
        var answer = new HttpAnswer(HttpStatus.Ok, [], HttpAnswerBody.None, IsRefusal: true, LeavesRequestBodyUnread: false, DropsExchange: true);

        var keepsConnectionOpen = await Writer(connection).WriteAsync(answer, new HttpRequestHead("GET", "/", new Version(1, 1), [new HttpRequestField("Host", "a")]));

        Assert.IsFalse(keepsConnectionOpen);
        Assert.IsTrue(connection.Aborted);
        Assert.AreEqual(0, connection.WrittenBytes.Length);
    }
    [TestMethod]
    public async Task WriteRefusalAsync_AnswerThatDrainsNothingBeforeClose_WritesTheBodyAndLeavesTheRequestBodyUnread()
    {
        var connection = new InMemoryConnection([Ascii("unread body")]);
        var answer = new HttpAnswer(
            HttpStatus.BadRequest,
            [new("Content-Length", "3")],
            new HttpAnswerBody.Bytes(Ascii("abc")),
            IsRefusal: true,
            LeavesRequestBodyUnread: true,
            DrainsBeforeClose: false);

        var keepsConnectionOpen = await Writer(connection).WriteRefusalAsync(answer);

        Assert.IsFalse(keepsConnectionOpen);
        Assert.AreEqual("HTTP/1.1 400 Bad Request\r\nContent-Length: 3\r\nConnection: close\r\n\r\nabc", Latin1(connection.WrittenBytes));
        Assert.AreEqual("unread body", await ReadRestAsync(connection));
    }

    [TestMethod]
    public async Task WriteRefusalAsync_AnswerThatDrainsBeforeClose_ReadsWhatTheClientStillSends()
    {
        var connection = new InMemoryConnection([Ascii("unread body")]);
        var answer = new HttpAnswer(HttpStatus.BadRequest, [new("Content-Length", "0")], HttpAnswerBody.None, IsRefusal: true, LeavesRequestBodyUnread: true);

        await Writer(connection).WriteRefusalAsync(answer);

        Assert.AreEqual(string.Empty, await ReadRestAsync(connection));
    }

    [TestMethod]
    public async Task WriteAsync_ClosingAnswerThatDrainsNothingBeforeClose_HalfClosesAndLeavesTheRequestBodyUnread()
    {
        var connection = new InMemoryConnection([Ascii("unread body")]);
        var answer = new HttpAnswer(
            HttpStatus.Ok,
            [new("Content-Length", "0")],
            HttpAnswerBody.None,
            IsRefusal: false,
            LeavesRequestBodyUnread: true,
            DrainsBeforeClose: false);

        var keepsConnectionOpen = await Writer(connection).WriteAsync(answer, new HttpRequestHead("PUT", "/", new Version(1, 1), [new HttpRequestField("Host", "a")]));

        Assert.IsFalse(keepsConnectionOpen);
        Assert.AreEqual("HTTP/1.1 200 OK\r\nContent-Length: 0\r\nConnection: close\r\n\r\n", Latin1(connection.WrittenBytes));
        Assert.AreEqual("unread body", await ReadRestAsync(connection));
    }

    [TestMethod]
    public async Task WriteAsync_StreamedBodyOverHttp11_WritesEachPieceAsAChunkThenTheLastChunk()
    {
        var connection = new InMemoryConnection([]);
        var answer = new HttpAnswer(HttpStatus.Ok, [new("Content-Type", "text/plain")], Streamed("Wiki", string.Empty, "pedia in\r\n\r\nchunks."), IsRefusal: false, LeavesRequestBodyUnread: false);

        var keepsConnectionOpen = await Writer(connection).WriteAsync(answer, new HttpRequestHead("GET", "/", new Version(1, 1), [new HttpRequestField("Host", "a")]));

        // RFC 9112 section 7.1: size in hexadecimal, CRLF, data, CRLF; the last chunk 0 and the empty trailer section.
        Assert.IsTrue(keepsConnectionOpen);
        Assert.AreEqual(
            "HTTP/1.1 200 OK\r\nContent-Type: text/plain\r\nTransfer-Encoding: chunked\r\n\r\n4\r\nWiki\r\n13\r\npedia in\r\n\r\nchunks.\r\n0\r\n\r\n",
            Latin1(connection.WrittenBytes));
    }

    [TestMethod]
    public async Task WriteAsync_StreamedBodyOverHttp10_WritesThePiecesAsTheyAreAndClosesTheConnection()
    {
        var connection = new InMemoryConnection([]);
        var answer = new HttpAnswer(HttpStatus.Ok, [], Streamed("ab", "c"), IsRefusal: false, LeavesRequestBodyUnread: false);

        var keepsConnectionOpen = await Writer(connection).WriteAsync(answer, new HttpRequestHead("GET", "/", new Version(1, 0), [new HttpRequestField("Connection", "keep-alive")]));

        Assert.IsFalse(keepsConnectionOpen);
        Assert.AreEqual("HTTP/1.1 200 OK\r\nConnection: close\r\n\r\nabc", Latin1(connection.WrittenBytes));
    }

    private static HttpAnswerBody.Streamed Streamed(params string[] pieces) => new(async (writeAsync, cancellationToken) =>
    {
        foreach (var piece in pieces)
        {
            await writeAsync(Ascii(piece), cancellationToken);
        }
    });

    // What the client sent that the writer left unread, read until the client half-closes.
    private async Task<string> ReadRestAsync(InMemoryConnection connection)
    {
        var rest = new List<byte>();
        var buffer = new byte[64];
        int read;
        while ((read = await connection.ReadAsync(buffer, TestContext.CancellationToken)) > 0)
        {
            rest.AddRange(buffer.AsSpan(0, read));
        }

        return Latin1([.. rest]);
    }

    private Http1AnswerWriter Writer(InMemoryConnection connection)
    {
        var context = Context(new RecordingExchangeLog(), new FixedTimeProvider(Now), TestContext.CancellationToken);
        var reader = new HttpConnectionReader(connection, context.Limits.MaxRequestHeadBytes);

        return new Http1AnswerWriter(connection, new HttpUnreadRequestDrainer(reader, context), context);
    }
}
