using System.Buffers;
using System.Net;
using System.Text;
using Surl.Protocol.Abstractions;

namespace Surl.Extended.Protocol.Grpc;

/// <summary>
/// <see cref="GrpcProtocolServer"/> answering gRPC-Web over HTTP/1.1 (PROTOCOL-WEB "HTTP wire protocols",
/// "Message framing" and "Text-encoded (response) streams"; RFC 9112 sections 6 and 7.1; ADR-0116
/// amendment 2 decision 13), on in-memory connections whose request bytes are written by hand. The reply
/// is chunked, so each frame is one chunk and the body ends with the last chunk <c>0 CRLF CRLF</c>.
/// </summary>
[TestClass]
public sealed class GrpcHttp1Tests
{
    private const string Echo = "/surl.test.Echo/Echo";
    private const string AcceptEncoding = "grpc-accept-encoding: identity,deflate,gzip";

    // Echo's request and reply: field 1, LEN, "hi" (the protobuf encoding guide); framed it is 9 bytes.
    private static readonly byte[] Hi = [0x0A, 0x02, 0x68, 0x69];
    private static readonly byte[] FramedHi = GrpcHttp2TestFrames.Message(Hi);

    // "grpc-status: 0\r\n" is 16 bytes, so the trailers frame is 80, 00 00 00 10 and 16 bytes: 21 = 0x15.
    private static readonly byte[] OkTrailersFrame = [0x80, 0x00, 0x00, 0x00, 0x10, .. "grpc-status: 0\r\n"u8];

    private static readonly byte[] OkReplyChunks =
    [
        .. "9\r\n"u8, .. FramedHi, .. "\r\n"u8,
        .. "15\r\n"u8, .. OkTrailersFrame, .. "\r\n"u8,
        .. "0\r\n\r\n"u8,
    ];

    public TestContext TestContext { get; set; } = null!;

    [TestMethod]
    public async Task ServeAsync_UnaryEchoAsGrpcWebProtoOverHttp11_RepliesTheHeadThenOneChunkPerFrameThenTheLastChunk()
    {
        var connection = await ServeAsync(PostEcho("application/grpc-web+proto", FramedHi));

        CollectionAssert.AreEqual(
            (byte[])[.. OkHead("application/grpc-web+proto"), .. OkReplyChunks],
            connection.WrittenBytes);
        Assert.IsFalse(connection.Aborted);
    }

    [TestMethod]
    public async Task ServeAsync_TwoCallsOnOneConnection_AreBothServedAndTheConnectionStaysOpen()
    {
        var connection = await ServeAsync(
            PostEcho("application/grpc-web+proto", FramedHi),
            PostEcho("application/grpc-web+proto", FramedHi));

        byte[] one = [.. OkHead("application/grpc-web+proto"), .. OkReplyChunks];
        CollectionAssert.AreEqual((byte[])[.. one, .. one], connection.WrittenBytes);
    }

    [TestMethod]
    public async Task ServeAsync_ConnectionCloseRequest_IsAnsweredWithConnectionCloseAndNothingMoreIsRead()
    {
        var connection = await ServeAsync(
            PostEcho("application/grpc-web+proto", FramedHi, "Connection: keep-alive, Close"),
            PostEcho("application/grpc-web+proto", FramedHi));

        var text = Encoding.Latin1.GetString(connection.WrittenBytes);
        StringAssert.Contains(text, "Transfer-Encoding: chunked\r\nConnection: close\r\n\r\n");
        Assert.AreEqual(1, text.Split("HTTP/1.1 200 OK").Length - 1);
    }

    [TestMethod]
    public async Task ServeAsync_UnknownMethod_IsTrailersOnlyWithAContentLengthOfZero()
    {
        var connection = await ServeAsync(Post("/x/y", "application/grpc-web+proto", FramedHi));

        Assert.AreEqual(
            "HTTP/1.1 200 OK\r\ncontent-type: application/grpc-web+proto\r\ngrpc-status: 12\r\ngrpc-message: unknown service\r\n"
                + AcceptEncoding + "\r\nContent-Length: 0\r\n\r\n",
            Encoding.Latin1.GetString(connection.WrittenBytes));
    }

    [TestMethod]
    public async Task ServeAsync_FormatThatIsNotServed_IsUnimplementedContentTypeNotServed()
    {
        var connection = await ServeAsync(PostEcho("application/grpc-web+json", FramedHi));

        Assert.AreEqual(
            "HTTP/1.1 200 OK\r\ncontent-type: application/grpc-web\r\ngrpc-status: 12\r\ngrpc-message: content-type not served\r\n"
                + AcceptEncoding + "\r\nContent-Length: 0\r\n\r\n",
            Encoding.Latin1.GetString(connection.WrittenBytes));
    }

    [TestMethod]
    public async Task ServeAsync_TextRequestAndReply_AreBase64WithEachFrameInItsOwnChunk()
    {
        var connection = await ServeAsync(PostEcho("application/grpc-web-text+proto", Encoding.ASCII.GetBytes(Convert.ToBase64String(FramedHi))));

        var message = Convert.ToBase64String(FramedHi);
        var trailers = Convert.ToBase64String(OkTrailersFrame);
        Assert.AreEqual(
            Encoding.Latin1.GetString(OkHead("application/grpc-web-text+proto"))
                + message.Length.ToString("x") + "\r\n" + message + "\r\n"
                + trailers.Length.ToString("x") + "\r\n" + trailers + "\r\n0\r\n\r\n",
            Encoding.Latin1.GetString(connection.WrittenBytes));
    }

    [TestMethod]
    public async Task ServeAsync_ChunkedRequestBodyWithAnExtensionAndATrailerField_IsDecodedAndAnswered()
    {
        byte[] request =
        [
            .. Encoding.ASCII.GetBytes("POST " + Echo + " HTTP/1.1\r\nHost: x\r\nContent-Type: application/grpc-web+proto\r\nTransfer-Encoding: chunked\r\n\r\n"),
            .. "5;extension=1\r\n"u8, .. FramedHi[..5], .. "\r\n"u8,
            .. "4\r\n"u8, .. FramedHi[5..], .. "\r\n"u8,
            .. "0\r\nx-trailer: 1\r\nx\n\r\n"u8,
        ];

        var connection = await ServeAsync(request);

        CollectionAssert.AreEqual((byte[])[.. OkHead("application/grpc-web+proto"), .. OkReplyChunks], connection.WrittenBytes);
    }

    [TestMethod]
    public async Task ServeAsync_ExpectContinue_IsAnsweredWithTheInterimResponseFirst()
    {
        var connection = await ServeAsync(PostEcho("application/grpc-web+proto", FramedHi, "Expect: 100-continue"));

        CollectionAssert.AreEqual(
            (byte[])[.. "HTTP/1.1 100 Continue\r\n\r\n"u8, .. OkHead("application/grpc-web+proto"), .. OkReplyChunks],
            connection.WrittenBytes);
    }

    [TestMethod]
    public async Task ServeAsync_ChunkedBodyWithExpectContinueAndATrailerSectionEndedByABareLineFeed_IsAnsweredAfterTheInterimResponse()
    {
        byte[] request =
        [
            .. Encoding.ASCII.GetBytes($"POST {Echo} HTTP/1.1\r\nHost: x\r\nContent-Type: application/grpc-web+proto\r\nTransfer-Encoding: chunked\r\nExpect: 100-continue\r\n\r\n"),
            .. "9\r\n"u8, .. FramedHi, .. "\r\n"u8,
            .. "0\r\n\n"u8,
        ];

        var connection = await ServeAsync(request);

        CollectionAssert.AreEqual(
            (byte[])[.. "HTTP/1.1 100 Continue\r\n\r\n"u8, .. OkHead("application/grpc-web+proto"), .. OkReplyChunks],
            connection.WrittenBytes);
    }

    [TestMethod]
    public async Task ServeAsync_PostWithNoBodyAndNoMaxFilesize_IsAUnaryCallWithNoRequestMessage()
    {
        var context = Context() with { Limits = ExchangeLimits.Default with { MaxUploadBytes = 0 } };

        var connection = await ServeAsync(context, Encoding.ASCII.GetBytes($"POST {Echo} HTTP/1.1\r\nHost: x\r\nContent-Type: application/grpc-web+proto\r\n\r\n"));

        Assert.AreEqual(
            "HTTP/1.1 200 OK\r\ncontent-type: application/grpc-web+proto\r\ngrpc-status: 12\r\ngrpc-message: request cardinality violation\r\n"
                + AcceptEncoding + "\r\nContent-Length: 0\r\n\r\n",
            Encoding.Latin1.GetString(connection.WrittenBytes));
    }

    [TestMethod]
    public async Task ServeAsync_TextBodyUnderMaxFilesize_IsAnswered()
    {
        var context = Context() with { Limits = ExchangeLimits.Default with { MaxUploadBytes = 100 } };

        var connection = await ServeAsync(context, PostEcho("application/grpc-web-text+proto", Encoding.ASCII.GetBytes(Convert.ToBase64String(FramedHi))));

        StringAssert.Contains(Encoding.Latin1.GetString(connection.WrittenBytes), "Transfer-Encoding: chunked\r\n\r\n");
    }

    [TestMethod]
    public async Task ServeAsync_GetRequest_Is405WithAllowPostAndConnectionClose()
    {
        var connection = await ServeAsync("GET / HTTP/1.1\r\nHost: x\r\n\r\n"u8.ToArray());

        Assert.AreEqual(
            "HTTP/1.1 405 Method Not Allowed\r\nAllow: POST\r\nContent-Length: 0\r\nConnection: close\r\n\r\n",
            Encoding.Latin1.GetString(connection.WrittenBytes));
    }

    [TestMethod]
    [DataRow("Content-Type: application/grpc", DisplayName = "native gRPC")]
    [DataRow("Content-Type: application/grpc+proto", DisplayName = "native gRPC with a format")]
    [DataRow("Content-Type: text/plain", DisplayName = "another type")]
    [DataRow("X-Other: 1", DisplayName = "no content-type")]
    public async Task ServeAsync_ContentTypeThatIsNotGrpcWeb_Is415WithConnectionClose(string field)
    {
        var connection = await ServeAsync(Encoding.ASCII.GetBytes($"POST {Echo} HTTP/1.1\r\nHost: x\r\n{field}\r\nContent-Length: 0\r\n\r\n"));

        Assert.AreEqual(
            "HTTP/1.1 415 Unsupported Media Type\r\nContent-Length: 0\r\nConnection: close\r\n\r\n",
            Encoding.Latin1.GetString(connection.WrittenBytes));
    }

    [TestMethod]
    [DataRow("Content-Length: x", DisplayName = "a Content-Length that is not a number")]
    [DataRow("Transfer-Encoding: gzip", DisplayName = "a transfer coding that is not chunked")]
    public async Task ServeAsync_BodyFramingThatCannotBeRead_Is400(string field)
    {
        var connection = await ServeAsync(Encoding.ASCII.GetBytes($"POST {Echo} HTTP/1.1\r\nHost: x\r\nContent-Type: application/grpc-web\r\n{field}\r\n\r\n"));

        Assert.AreEqual(BadRequest, Encoding.Latin1.GetString(connection.WrittenBytes));
    }

    [TestMethod]
    [DataRow("zz\r\n", DisplayName = "a chunk size that is not hexadecimal")]
    [DataRow("\r\n", DisplayName = "an empty chunk size")]
    [DataRow("11111111111111111\r\n", DisplayName = "a chunk size of too many digits")]
    [DataRow("5", DisplayName = "a chunk size line the client never ended")]
    [DataRow("5\r\nhello\n", DisplayName = "chunk data ended by a bare line feed")]
    [DataRow("0\r\nx-trailer: 1", DisplayName = "a trailer section the client never ended")]
    public async Task ServeAsync_ChunkedBodyThatIsMalformed_Is400AndTheConnectionCloses(string body)
    {
        var connection = await ServeAsync(Encoding.ASCII.GetBytes(ChunkedHead + body));

        Assert.AreEqual(BadRequest, Encoding.Latin1.GetString(connection.WrittenBytes));
    }

    [TestMethod]
    [DataRow("5\r\nab", DisplayName = "a chunked body the client abandons")]
    public async Task ServeAsync_ChunkedBodyTheClientLeavesPartWay_IsAnsweredWithNothing(string body)
    {
        var connection = await ServeAsync(Encoding.ASCII.GetBytes(ChunkedHead + body));

        Assert.IsEmpty(connection.WrittenBytes);
    }

    [TestMethod]
    public async Task ServeAsync_ContentLengthBodyTheClientLeavesPartWay_IsAnsweredWithNothing()
    {
        var connection = await ServeAsync(Encoding.ASCII.GetBytes($"POST {Echo} HTTP/1.1\r\nHost: x\r\nContent-Type: application/grpc-web\r\nContent-Length: 9\r\n\r\nab"));

        Assert.IsEmpty(connection.WrittenBytes);
    }

    [TestMethod]
    [DataRow(false, DisplayName = "Content-Length")]
    [DataRow(true, DisplayName = "chunked")]
    public async Task ServeAsync_BodyPastMaxFilesize_IsResourceExhaustedAndTheConnectionCloses(bool isChunked)
    {
        byte[] message = GrpcHttp2TestFrames.Message(new byte[15]);
        var head = isChunked
            ? ChunkedHead
            : $"POST {Echo} HTTP/1.1\r\nHost: x\r\nContent-Type: application/grpc-web+proto\r\nContent-Length: {message.Length}\r\n\r\n";
        byte[] request = isChunked
            ? [.. Encoding.ASCII.GetBytes(head), .. "14\r\n"u8, .. message, .. "\r\n0\r\n\r\n"u8]
            : [.. Encoding.ASCII.GetBytes(head), .. message];
        var context = Context() with { Limits = ExchangeLimits.Default with { MaxUploadBytes = 10 } };

        var connection = await ServeAsync(context, request);

        Assert.AreEqual(
            "HTTP/1.1 200 OK\r\ncontent-type: application/grpc-web+proto\r\ngrpc-status: 8\r\ngrpc-message: call larger than the limit\r\n"
                + AcceptEncoding + "\r\nContent-Length: 0\r\nConnection: close\r\n\r\n",
            Encoding.Latin1.GetString(connection.WrittenBytes));
    }

    [TestMethod]
    public async Task ServeAsync_HeadPastMaxRequestHeadBytes_Is431()
    {
        var context = Context() with { Limits = ExchangeLimits.Default with { MaxRequestHeadBytes = 40 } };

        var connection = await ServeAsync(context, Encoding.ASCII.GetBytes($"POST {Echo} HTTP/1.1\r\nHost: x\r\nX-Padding: 0123456789\r\n\r\n"));

        Assert.AreEqual(
            "HTTP/1.1 431 Request Header Fields Too Large\r\nContent-Length: 0\r\nConnection: close\r\n\r\n",
            Encoding.Latin1.GetString(connection.WrittenBytes));
    }

    [TestMethod]
    [DataRow("POST /x HTTP/1.1\r\nbad header line\r\n\r\n", "400 Bad Request", DisplayName = "a malformed field line")]
    [DataRow("POST /x HTTP/1.1\r\nHost : x\r\n\r\n", "400 Bad Request", DisplayName = "whitespace before the colon")]
    [DataRow("POST\r\n\r\n", "400 Bad Request", DisplayName = "a malformed request line")]
    [DataRow("POST /x HTTP/2.0\r\n\r\n", "505 HTTP Version Not Supported", DisplayName = "a version that is not 1.x")]
    public async Task ServeAsync_LaterHeadThatCannotBeRead_IsRefusedAndTheConnectionCloses(string second, string status)
    {
        var connection = await ServeAsync(PostEcho("application/grpc-web+proto", FramedHi), Encoding.ASCII.GetBytes(second));

        var expectedRefusal = $"HTTP/1.1 {status}\r\nContent-Length: 0\r\nConnection: close\r\n\r\n";
        Assert.AreEqual(
            Encoding.Latin1.GetString([.. OkHead("application/grpc-web+proto"), .. OkReplyChunks]) + expectedRefusal,
            Encoding.Latin1.GetString(connection.WrittenBytes));
    }

    [TestMethod]
    public async Task ServeAsync_FirstHeadWithAMalformedFieldLine_Is400()
    {
        var connection = await ServeAsync("POST /x HTTP/1.1\r\nbad header line\r\n\r\n"u8.ToArray());

        Assert.AreEqual(BadRequest, Encoding.Latin1.GetString(connection.WrittenBytes));
    }

    [TestMethod]
    [DataRow("FOO\r\n\r\n", DisplayName = "a request line that is not one")]
    [DataRow("POST /x HTTP/2.0\r\n\r\n", DisplayName = "a version that is not 1.x")]
    public async Task ServeAsync_FirstHeadThatIsNotARequestLine_IsAnsweredGoAwayProtocolError(string head)
    {
        var connection = await ServeAsync(Encoding.ASCII.GetBytes(head));

        CollectionAssert.AreEqual(GoAway, connection.WrittenBytes);
        Assert.IsTrue(connection.WritesCompleted);
    }

    [TestMethod]
    [DataRow(new byte[] { 0x16, 0x03, 0x01, 0x02, 0x00 }, DisplayName = "a TLS hello on a plain port")]
    [DataRow(new byte[] { 0x47, 0x45, 0x54, 0x00 }, DisplayName = "a method with a control character")]
    public async Task ServeAsync_BytesThatAreNoMethod_AreAnsweredGoAwayProtocolError(byte[] bytes)
    {
        var connection = await ServeAsync(bytes);

        CollectionAssert.AreEqual(GoAway, connection.WrittenBytes);
        Assert.IsTrue(connection.WritesCompleted);
    }

    [TestMethod]
    public async Task ServeAsync_ClientClosesInsideTheHead_IsAnsweredWithNothing()
    {
        var connection = await ServeAsync("POST /surl.test.Echo/Echo HT"u8.ToArray());

        Assert.IsEmpty(connection.WrittenBytes);
    }

    [TestMethod]
    public async Task ServeAsync_HeadThatStallsAfterItsFirstBytes_Is408WhenTheHeadTimeoutRunsOut()
    {
        var clock = new ManuallyAdvancedTimeProvider();
        var headTimeout = TimeSpan.FromSeconds(30);
        var context = new ExchangeContext(
            1,
            new ListenUrl("grpc", "127.0.0.1", 80).WithBoundPort(80),
            new IPEndPoint(IPAddress.Loopback, 80),
            new IPEndPoint(IPAddress.Loopback, 50000),
            new RecordingExchangeLog(),
            clock,
            TestContext.CancellationToken)
        {
            Limits = ExchangeLimits.Default with { HeadTimeout = headTimeout },
        };
        var connection = new InMemoryConnection(["POST /surl.test.Echo/Echo HTTP/1.1\r\nHost: x\r\n"u8.ToArray()], peerHalfClosesWhenExhausted: false);

        var serving = new GrpcProtocolServer(new AnonymousAuthenticationPolicy()).ServeAsync(connection, context);
        while (clock.PendingTimerCount == 0)
        {
            await Task.Delay(TimeSpan.FromMilliseconds(5), TestContext.CancellationToken);
        }

        clock.Advance(headTimeout);
        await serving.WaitAsync(TimeSpan.FromSeconds(30), TestContext.CancellationToken);

        Assert.AreEqual(
            "HTTP/1.1 408 Request Timeout\r\nContent-Length: 0\r\nConnection: close\r\n\r\n",
            Encoding.Latin1.GetString(connection.WrittenBytes));
    }

    [TestMethod]
    public async Task ServeAsync_DropRule_ClosesTheConnectionWithNoResponse()
    {
        var context = Context() with
        {
            Faults = new ScriptedFaultPlan(new FaultRule("f1", FaultKind.Drop) { Scheme = "grpc", Command = "Echo", Path = Echo }),
        };

        var connection = await ServeAsync(context, PostEcho("application/grpc-web+proto", FramedHi));

        Assert.IsEmpty(connection.WrittenBytes);
        Assert.IsTrue(connection.Aborted);
    }

    [TestMethod]
    public async Task ServeAsync_ServerStreamingCall_WritesEachReplyAsItsOwnChunkInOrder()
    {
        // Expand: message "a", count 2 (EchoRequest fields 1 and 2).
        byte[] expand = [0x0A, 0x01, 0x61, 0x10, 0x02];
        var connection = await ServeAsync(Post("/surl.test.Echo/Expand", "application/grpc-web+proto", GrpcHttp2TestFrames.Message(expand)));

        var text = Encoding.Latin1.GetString(connection.WrittenBytes);
        StringAssert.Contains(text, "\r\nTransfer-Encoding: chunked\r\n\r\n");
        // Each reply is 0A 01 61 (index 0) or 0A 01 61 10 01 (index 1), framed with 5 bytes: 8 and 10 bytes.
        StringAssert.Contains(text, "8\r\n\0\0\0\0\u0003\n\u0001a\r\n");
        StringAssert.EndsWith(text, "\r\n0\r\n\r\n");
    }

    [TestMethod]
    public void CreateRedactor_Http11RequestHead_MasksTheAuthorizationAndTheApiKeysAndKeepsTheRest()
    {
        var redactor = new GrpcProtocolServer(new AnonymousAuthenticationPolicy()).CreateRedactor(new ExchangeRedactionContext(1, "grpc"));
        var output = new ArrayBufferWriter<byte>();

        redactor.Redact("POST /surl.test.Echo/Echo HTTP/1.1\r\nAuthorization: Bearer sekret-token\r\nX-Api-Key: sekret-key\r\nHost: x\r\n\r\n"u8, output);
        redactor.ObserveSent("HTTP/1.1 200 OK\r\n"u8);
        redactor.Flush(output);

        var logged = Encoding.Latin1.GetString(output.WrittenSpan);
        Assert.DoesNotContain("sekret", logged);
        StringAssert.Contains(logged, "Authorization: Bearer ****");
        StringAssert.Contains(logged, "Host: x");
    }

    [TestMethod]
    public void CreateRedactor_NothingReceived_FlushesNothing()
    {
        var redactor = new GrpcProtocolServer(new AnonymousAuthenticationPolicy()).CreateRedactor(new ExchangeRedactionContext(1, "grpc"));
        var output = new ArrayBufferWriter<byte>();

        redactor.Flush(output);

        Assert.AreEqual(0, output.WrittenCount);
    }

    [TestMethod]
    public void CreateRedactor_HeadSplitAcrossReads_IsMaskedOnceWhole()
    {
        var redactor = new GrpcProtocolServer(new AnonymousAuthenticationPolicy()).CreateRedactor(new ExchangeRedactionContext(1, "grpc"));
        var output = new ArrayBufferWriter<byte>();

        redactor.Redact("PO"u8, output);
        redactor.Redact("ST / HTTP/1.1\r\nAuthorization: Basic c2VrcmV0\r\n\r\n"u8, output);
        redactor.Flush(output);

        Assert.DoesNotContain("c2VrcmV0", Encoding.Latin1.GetString(output.WrittenSpan));
    }

    private const string BadRequest = "HTTP/1.1 400 Bad Request\r\nContent-Length: 0\r\nConnection: close\r\n\r\n";

    private static readonly byte[] GoAway = [0, 0, 8, 7, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 1];

    private static string ChunkedHead => $"POST {Echo} HTTP/1.1\r\nHost: x\r\nContent-Type: application/grpc-web+proto\r\nTransfer-Encoding: chunked\r\n\r\n";

    // The response head of a call that wrote replies: Surl.Http2's header block order, then the chunked framing.
    private static byte[] OkHead(string contentType) =>
        Encoding.Latin1.GetBytes($"HTTP/1.1 200 OK\r\ncontent-type: {contentType}\r\n{AcceptEncoding}\r\nTransfer-Encoding: chunked\r\n\r\n");

    private static byte[] PostEcho(string contentType, byte[] body, string? extraField = null) => Post(Echo, contentType, body, extraField);

    private static byte[] Post(string path, string contentType, byte[] body, string? extraField = null) =>
    [
        .. Encoding.ASCII.GetBytes($"POST {path} HTTP/1.1\r\nHost: x\r\nContent-Type: {contentType}\r\n{(extraField is null ? string.Empty : extraField + "\r\n")}Content-Length: {body.Length}\r\n\r\n"),
        .. body,
    ];

    private Task<InMemoryConnection> ServeAsync(params byte[][] reads) => ServeAsync(Context(), reads);

    private async Task<InMemoryConnection> ServeAsync(ExchangeContext context, params byte[][] reads)
    {
        var connection = new InMemoryConnection(reads.Select(read => (ReadOnlyMemory<byte>)read));

        await new GrpcProtocolServer(new AnonymousAuthenticationPolicy()).ServeAsync(connection, context);

        return connection;
    }

    private ExchangeContext Context() => new(
        1,
        new ListenUrl("grpc", "127.0.0.1", 80).WithBoundPort(80),
        new IPEndPoint(IPAddress.Loopback, 80),
        new IPEndPoint(IPAddress.Loopback, 50000),
        new RecordingExchangeLog(),
        new ShortTimersOnlyTimeProvider(),
        TestContext.CancellationToken);
}
