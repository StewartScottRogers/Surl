using Surl.Protocol.Abstractions;

namespace Surl.Protocol.Http;

/// <summary>
/// Drives <see cref="Http3StreamAnswerWriter"/> over the in-memory QUIC test connection with a handler
/// that answers with a streamed body (RFC 9114 section 4.1).
/// </summary>
[TestClass]
public sealed class Http3StreamAnswerWriterTests
{
    private const ulong H3InternalError = 0x102;

    public TestContext TestContext { get; set; } = null!;

    private CancellationToken Token => TestContext.CancellationToken;

    [TestMethod]
    [Timeout(60000, CooperativeCancellation = true)]
    public async Task ServeRequestStreamAsync_StreamedBody_SendsHeadersWithNoContentLengthThenDataPerPieceThenFin()
    {
        using var client = new Http3TestClient { Handler = new StreamedAnswerHandler(StreamedBody("data: one\n\n", string.Empty, "data: two\n\n")) };
        await client.StartAsync(Token);

        client.Send(0, client.Request("GET", "/events"), fin: true);
        await client.UntilAsync(() => client.HasEnded(0), Token);

        var response = client.Response(0);
        Assert.AreEqual("200", response.Status);
        Assert.IsFalse(response.Fields.Any(field => field.Name == "content-length"));
        Assert.AreEqual("data: one\n\ndata: two\n\n", response.BodyText);
        Assert.IsTrue(response.Fin);
        Assert.IsNull(client.ResetCode(0));
    }

    [TestMethod]
    [Timeout(60000, CooperativeCancellation = true)]
    public async Task ServeRequestStreamAsync_StreamedBodyWhoseProducerThrows_ResetsTheResponseInternalError()
    {
        var body = new HttpAnswerBody.Streamed(async (write, token) =>
        {
            await write(HttpServerHarness.Ascii("one"), token);
            throw new InvalidOperationException("the source broke");
        });
        using var client = new Http3TestClient { Handler = new StreamedAnswerHandler(body) };
        await client.StartAsync(Token);

        client.Send(0, client.Request("GET", "/events"), fin: true);
        await client.UntilAsync(() => client.ResetCode(0) is not null, Token);
        await client.UntilNoteAsync(note => note.Contains("the source broke", StringComparison.Ordinal), Token);

        Assert.AreEqual(H3InternalError, client.ResetCode(0));
        Assert.IsNull(client.CloseCode);
    }

    [TestMethod]
    [Timeout(60000, CooperativeCancellation = true)]
    public async Task ServeRequestStreamAsync_StreamedBodyWhoseProducerIsCancelled_ResetsTheResponse()
    {
        var body = new HttpAnswerBody.Streamed((_, _) => Task.FromCanceled(new CancellationToken(canceled: true)));
        using var client = new Http3TestClient { Handler = new StreamedAnswerHandler(body) };
        await client.StartAsync(Token);

        client.Send(0, client.Request("GET", "/events"), fin: true);
        await client.UntilAsync(() => client.ResetCode(0) is not null, Token);

        Assert.AreEqual(H3InternalError, client.ResetCode(0));
    }

    [TestMethod]
    [Timeout(60000, CooperativeCancellation = true)]
    public async Task ServeRequestStreamAsync_StreamedBodyWhoseWriteFails_DoesNotCountItAsTheProducersFailure()
    {
        var body = new HttpAnswerBody.Streamed((write, _) => write(HttpServerHarness.Ascii("one"), new CancellationToken(canceled: true)).AsTask());
        using var client = new Http3TestClient { Handler = new StreamedAnswerHandler(body) };
        await client.StartAsync(Token);

        client.Send(0, client.Request("GET", "/events"), fin: true);
        await client.UntilAsync(() => client.ResetCode(0) is not null, Token);

        Assert.IsFalse(client.Log.Notes.ToArray().Any(note => note.Contains("producer failed", StringComparison.Ordinal)));
    }

    private static HttpAnswerBody.Streamed StreamedBody(params string[] pieces) =>
        new(async (write, token) =>
        {
            foreach (var piece in pieces)
            {
                await write(HttpServerHarness.Ascii(piece), token);
            }
        });

    [TestMethod]
    [Timeout(60000, CooperativeCancellation = true)]
    public async Task ServeRequestStreamAsync_InterimResponses_AreHeadersFramesAheadOfTheFinalOne()
    {
        var interim = new HttpInterimResponse(new HttpStatus(104, "Upload Resumption Supported"), [new("Upload-Draft-Interop-Version", "6")]);
        var answer = new HttpAnswer(HttpStatus.Ok, [], new HttpAnswerBody.Bytes(HttpServerHarness.Ascii("hi")), IsRefusal: false, LeavesRequestBodyUnread: false, InterimResponses: [interim]);
        using var client = new Http3TestClient { Handler = new FixedHandler(answer) };
        await client.StartAsync(Token);

        client.Send(0, client.Request("GET", "/"), fin: true);
        await client.UntilAsync(() => client.HasEnded(0), Token);

        var response = client.Response(0);
        Assert.HasCount(2, response.FieldSections);
        Assert.AreEqual("104", response.FieldSections[0][0].Value);
        Assert.AreEqual("upload-draft-interop-version", response.FieldSections[0][1].Name);
        Assert.AreEqual("200", response.Status);
        Assert.AreEqual("hi", response.BodyText);
    }

    private sealed class FixedHandler(HttpAnswer answer) : IHttpRequestHandler
    {
        public Task<HttpAnswer> AnswerAsync(HttpRequest request, CancellationToken cancellationToken) => Task.FromResult(answer);
    }

    private sealed class StreamedAnswerHandler(HttpAnswerBody body) : IHttpRequestHandler
    {
        public Task<HttpAnswer> AnswerAsync(HttpRequest request, CancellationToken cancellationToken) =>
            Task.FromResult(new HttpAnswer(HttpStatus.Ok, [new("Content-Type", "text/event-stream")], body, IsRefusal: false, LeavesRequestBodyUnread: false));
    }
}
