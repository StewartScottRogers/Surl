using System.Net;
using System.Text;
using Surl.Http2;
using Surl.Protocol.Abstractions;
using static Surl.Extended.Protocol.Grpc.GrpcHttp2TestFrames;

namespace Surl.Extended.Protocol.Grpc;

/// <summary>
/// The gRPC server answering gRPC-Web over HTTP/2 (PROTOCOL-WEB "Content-Type", "Message framing" and
/// "Text-encoded (response) streams"; ADR-0116 amendment 2, decisions 10 to 12), driven through
/// <see cref="Http2ConnectionServer"/> with frames written by hand from those documents. The trailers
/// frame is spelt out byte for byte: <c>80</c> (the MSB set, "an uncompressed trailer"), the 4-byte
/// big-endian length, then <c>grpc-status: 0</c> and CRLF as ASCII.
/// </summary>
[TestClass]
public sealed class GrpcWebStreamHandlerTests
{
    private const string AcceptEncoding = "grpc-accept-encoding: identity,deflate,gzip";
    private const string EchoPath = "/surl.test.Echo/Echo";
    private const string ChatPath = "/surl.test.Echo/Chat";
    private const string CollectPath = "/surl.test.Echo/Collect";
    private const string ExpandPath = "/surl.test.Echo/Expand";

    // Echo's request and reply: field 1, LEN, "hi" (the protobuf encoding guide).
    private static readonly byte[] Hi = [0x0A, 0x02, 0x68, 0x69];

    // "grpc-status: 0\r\n" as ASCII: 16 bytes, so the frame's length is 00 00 00 10.
    private static readonly byte[] OkTrailersFrame =
    [
        0x80, 0x00, 0x00, 0x00, 0x10,
        0x67, 0x72, 0x70, 0x63, 0x2D, 0x73, 0x74, 0x61, 0x74, 0x75, 0x73, 0x3A, 0x20, 0x30, 0x0D, 0x0A,
    ];

    public TestContext TestContext { get; set; } = null!;

    [TestMethod]
    public async Task ServeStreamAsync_UnaryEchoAsGrpcWebProto_RepliesOneMessageFrameThenTheTrailersFrameAndNoHttp2Trailers()
    {
        var client = new GrpcHttp2TestFrames();

        var (fields, body, ended, resetCode) = await CallAsync(
            Handler(),
            client.Request(1, "POST", EchoPath, endStream: false, ("content-type", "application/grpc-web+proto")),
            Data(1, Message(Hi), endStream: true));

        Assert.AreEqual(":status: 200\ncontent-type: application/grpc-web+proto\n" + AcceptEncoding, Text(fields));
        CollectionAssert.AreEqual((byte[])[.. Message(Hi), .. OkTrailersFrame], body);
        Assert.IsTrue(ended);
        Assert.IsNull(resetCode);
    }

    [TestMethod]
    public async Task ServeStreamAsync_GrpcWebWithNoFormatAndNoTe_IsServedAndRepliesWithoutAFormat()
    {
        var client = new GrpcHttp2TestFrames();

        var (fields, body, _, _) = await CallAsync(
            Handler(),
            client.Request(1, "POST", EchoPath, endStream: false, ("content-type", "Application/GRPC-Web; charset=x")),
            Data(1, Message(Hi), endStream: true));

        Assert.AreEqual(":status: 200\ncontent-type: application/grpc-web\n" + AcceptEncoding, Text(fields));
        CollectionAssert.AreEqual((byte[])[.. Message(Hi), .. OkTrailersFrame], body);
    }

    [TestMethod]
    public async Task ServeStreamAsync_ServerStreamingEndingWithAStatus_WritesGrpcStatusAndThePercentEncodedGrpcMessageInTheTrailersFrame()
    {
        var client = new GrpcHttp2TestFrames();
        byte[] request = [.. Hi, 0x10, 0x01, 0x18, 0x09, 0x22, 0x02, 0x6E, 0x25];

        var (_, body, _, _) = await CallAsync(
            Handler(),
            client.Request(1, "POST", ExpandPath, endStream: false, ("content-type", "application/grpc-web+proto")),
            Data(1, Message(request), endStream: true));

        // "grpc-status: 9\r\n" is 16 bytes and "grpc-message: n%25\r\n" is 20, so the length is 36 = 0x24.
        byte[] expectedTrailers = [0x80, 0x00, 0x00, 0x00, 0x24, .. Encoding.ASCII.GetBytes("grpc-status: 9\r\ngrpc-message: n%25\r\n")];
        CollectionAssert.AreEqual((byte[])[.. Message(Hi), .. expectedTrailers], body);
    }

    [TestMethod]
    public async Task ServeStreamAsync_UnknownMethodAsGrpcWeb_IsTrailersOnlyInTheHeadersWithAnEmptyBody()
    {
        var client = new GrpcHttp2TestFrames();

        var (fields, body, ended, _) = await CallAsync(
            Handler(),
            client.Request(1, "POST", "/surl.test.Echo/Nope", endStream: false, ("content-type", "application/grpc-web+proto")),
            Data(1, Message(Hi), endStream: true));

        Assert.AreEqual(
            ":status: 200\ncontent-type: application/grpc-web+proto\ngrpc-status: 12\ngrpc-message: unknown method\n" + AcceptEncoding,
            Text(fields));
        Assert.IsEmpty(body);
        Assert.IsTrue(ended);
    }

    [TestMethod]
    public async Task ServeStreamAsync_GrpcWebWithAnUnservedFormat_IsTrailersOnlyContentTypeNotServedInGrpcWebType()
    {
        var client = new GrpcHttp2TestFrames();

        var (fields, body, _, _) = await CallAsync(
            Handler(),
            client.Request(1, "POST", EchoPath, endStream: false, ("content-type", "application/grpc-web+json")),
            Data(1, Message(Hi), endStream: true));

        Assert.AreEqual(
            ":status: 200\ncontent-type: application/grpc-web\ngrpc-status: 12\ngrpc-message: content-type not served\n" + AcceptEncoding,
            Text(fields));
        Assert.IsEmpty(body);
    }

    [TestMethod]
    [DataRow("application/grpc-webx")]
    [DataRow("application/grpc-web-textx")]
    [DataRow("application/grpc-web-text-proto")]
    public async Task ServeStreamAsync_ContentTypeThatOnlyBeginsLikeGrpcWeb_IsAnUnservedNativeContentType(string contentType)
    {
        var client = new GrpcHttp2TestFrames();

        var (fields, _, _, _) = await CallAsync(
            Handler(),
            client.Request(1, "POST", EchoPath, endStream: false, ("te", "trailers"), ("content-type", contentType)),
            Data(1, Message(Hi), endStream: true));

        Assert.AreEqual(
            ":status: 200\ncontent-type: application/grpc\ngrpc-status: 12\ngrpc-message: content-type not served\n" + AcceptEncoding,
            Text(fields));
    }

    [TestMethod]
    public async Task ServeStreamAsync_NativeGrpcStillNeedsTeAndAnswersWithHttp2Trailers()
    {
        var client = new GrpcHttp2TestFrames();

        var (withTe, body, _, _) = await CallAsync(Handler(), client.Call(1, EchoPath, endStream: false), Data(1, Message(Hi), endStream: true));
        var (withoutTe, _, _, _) = await CallAsync(
            Handler(),
            new GrpcHttp2TestFrames().Request(1, "POST", EchoPath, endStream: false, ("content-type", "application/grpc")),
            Data(1, Message(Hi), endStream: true));

        Assert.AreEqual(":status: 200\ncontent-type: application/grpc\n" + AcceptEncoding + "\ngrpc-status: 0", Text(withTe));
        CollectionAssert.AreEqual(Message(Hi), body);
        Assert.AreEqual(
            ":status: 200\ncontent-type: application/grpc\ngrpc-status: 13\ngrpc-message: te: trailers required\n" + AcceptEncoding,
            Text(withoutTe));
    }

    [TestMethod]
    public async Task ServeStreamAsync_GrpcWebCallUnderAnErrorFault_IsTrailersOnlyWithTheChosenStatus()
    {
        var client = new GrpcHttp2TestFrames();
        var rule = new FaultRule("f1", FaultKind.Error) { Scheme = "grpc", Command = "Echo", Reply = "14 try later" };
        var context = Context() with { Faults = new ScriptedFaultPlan(rule), Events = new RecordingSurlEventPublisher() };

        var (fields, body, ended, _) = await CallAsync(
            Handler(context: context),
            client.Request(1, "POST", EchoPath, endStream: false, ("content-type", "application/grpc-web+proto")),
            Data(1, Message(Hi), endStream: true));

        Assert.AreEqual(
            ":status: 200\ncontent-type: application/grpc-web+proto\ngrpc-status: 14\ngrpc-message: try later\n" + AcceptEncoding,
            Text(fields));
        Assert.IsEmpty(body);
        Assert.IsTrue(ended);
    }

    [TestMethod]
    public async Task ServeStreamAsync_GrpcWebCallLogged_NamesTheFormAndTheHttpVersion()
    {
        var client = new GrpcHttp2TestFrames();
        var log = new RecordingExchangeLog();

        await CallAsync(
            Handler(log: log),
            client.Request(1, "POST", EchoPath, endStream: false, ("content-type", "application/grpc-web+proto"), ("x-grpc-web", "1")),
            Data(1, Message(Hi), endStream: true));
        await CallAsync(
            Handler(log: log),
            new GrpcHttp2TestFrames().Request(1, "POST", EchoPath, endStream: false, ("content-type", "application/grpc-web-text")),
            Data(1, Encoding.ASCII.GetBytes(Convert.ToBase64String(Message(Hi))), endStream: true));

        Assert.Contains("gRPC-Web call /surl.test.Echo/Echo (binary, HTTP/2), metadata: content-type, x-grpc-web", log.Notes);
        Assert.Contains("gRPC-Web call /surl.test.Echo/Echo (text, HTTP/2), metadata: content-type", log.Notes);
    }

    [TestMethod]
    public async Task ServeStreamAsync_GrpcWebTextRequestSplitAtAwkwardPlaces_RepliesBase64OfTheMessageAndOfTheTrailersFrameSeparately()
    {
        var client = new GrpcHttp2TestFrames();
        var encoded = Encoding.ASCII.GetBytes(Convert.ToBase64String(Message(Hi)));

        // 9 bytes of message are 12 characters: split after 1, then 2 (mid-group both times), then the rest.
        var (fields, body, ended, _) = await CallAsync(
            Handler(),
            client.Request(1, "POST", EchoPath, endStream: false, ("content-type", "application/grpc-web-text+proto")),
            Data(1, encoded[..1], endStream: false),
            Data(1, encoded[1..3], endStream: false),
            Data(1, encoded[3..], endStream: true));

        Assert.AreEqual(":status: 200\ncontent-type: application/grpc-web-text+proto\n" + AcceptEncoding, Text(fields));
        Assert.AreEqual("AAAAAAQKAmhp" + Convert.ToBase64String(OkTrailersFrame), Encoding.ASCII.GetString(body));
        Assert.IsTrue(ended);
    }

    [TestMethod]
    public async Task ServeStreamAsync_GrpcWebTextMessagesEachPaddedAndSplitMidPadding_AreAllDecoded()
    {
        var client = new GrpcHttp2TestFrames();
        byte[] first = [0x0A, 0x01, 0x61];
        byte[] second = [0x0A, 0x02, 0x62, 0x63];
        var firstText = Convert.ToBase64String(Message(first));
        var secondText = Convert.ToBase64String(Message(second));
        Assert.EndsWith("=", firstText);
        var all = Encoding.ASCII.GetBytes(firstText + secondText);

        var (fields, body, _, _) = await CallAsync(
            Handler(),
            client.Request(1, "POST", CollectPath, endStream: false, ("content-type", "application/grpc-web-text")),
            Data(1, all[..(firstText.Length - 1)], endStream: false),
            Data(1, all[(firstText.Length - 1)..(firstText.Length + 2)], endStream: false),
            Data(1, all[(firstText.Length + 2)..], endStream: true));

        Assert.AreEqual(":status: 200\ncontent-type: application/grpc-web-text\n" + AcceptEncoding, Text(fields));
        var reply = Message([0x0A, 0x03, 0x61, 0x62, 0x63, 0x10, 0x02]);
        Assert.AreEqual(Convert.ToBase64String(reply) + Convert.ToBase64String(OkTrailersFrame), Encoding.ASCII.GetString(body));
    }

    [TestMethod]
    public async Task ServeStreamAsync_StreamedGrpcWebTextReplies_AreEachBase64EncodedAndWrittenWhole()
    {
        var client = new GrpcHttp2TestFrames();
        byte[] request = [.. Hi, 0x10, 0x02];

        var (_, body, _, _) = await CallAsync(
            Handler(),
            client.Request(1, "POST", ExpandPath, endStream: false, ("content-type", "application/grpc-web-text+proto")),
            Data(1, Encoding.ASCII.GetBytes(Convert.ToBase64String(Message(request))), endStream: true));

        var expected = Convert.ToBase64String(Message(Hi)) + Convert.ToBase64String(Message([.. Hi, 0x10, 0x01])) + Convert.ToBase64String(OkTrailersFrame);
        Assert.AreEqual(expected, Encoding.ASCII.GetString(body));
    }

    [TestMethod]
    [DataRow("application/grpc-web+proto", "application/grpc-web-text", true, "application/grpc-web-text+proto", DisplayName = "Accept names the text type")]
    [DataRow("application/grpc-web-text+proto", "application/grpc-web", false, "application/grpc-web+proto", DisplayName = "Accept names only the binary type")]
    [DataRow("application/grpc-web-text", "application/grpc-web, application/grpc-web-text+proto;q=0.5", true, "application/grpc-web-text", DisplayName = "text wins when both are named")]
    [DataRow("application/grpc-web", "*/*", false, "application/grpc-web", DisplayName = "Accept names neither, so the request's form")]
    public async Task ServeStreamAsync_AcceptHeader_ChoosesTheReplyForm(string contentType, string accept, bool replyIsText, string replyContentType)
    {
        var client = new GrpcHttp2TestFrames();
        var requestBody = contentType.Contains("-text", StringComparison.Ordinal)
            ? Encoding.ASCII.GetBytes(Convert.ToBase64String(Message(Hi)))
            : Message(Hi);

        var (fields, body, _, _) = await CallAsync(
            Handler(),
            client.Request(1, "POST", EchoPath, endStream: false, ("content-type", contentType), ("accept", accept)),
            Data(1, requestBody, endStream: true));

        Assert.AreEqual(":status: 200\ncontent-type: " + replyContentType + "\n" + AcceptEncoding, Text(fields));
        var expectedBody = (byte[])[.. Message(Hi), .. OkTrailersFrame];
        CollectionAssert.AreEqual(
            replyIsText ? Encoding.ASCII.GetBytes(Convert.ToBase64String(expectedBody[..9]) + Convert.ToBase64String(expectedBody[9..])) : expectedBody,
            body);
    }

    [TestMethod]
    public async Task ServeStreamAsync_GrpcWebTextTrailersOnly_HasAnEmptyBody()
    {
        var client = new GrpcHttp2TestFrames();

        var (fields, body, ended, _) = await CallAsync(
            Handler(),
            client.Request(1, "POST", "/x/y", endStream: false, ("content-type", "application/grpc-web-text+proto")),
            Data(1, Encoding.ASCII.GetBytes("AAAA"), endStream: true));

        Assert.AreEqual(
            ":status: 200\ncontent-type: application/grpc-web-text+proto\ngrpc-status: 12\ngrpc-message: unknown service\n" + AcceptEncoding,
            Text(fields));
        Assert.IsEmpty(body);
        Assert.IsTrue(ended);
    }

    [TestMethod]
    [DataRow("AAAA!AAA", DisplayName = "a character outside the alphabet")]
    [DataRow("AA=A", DisplayName = "padding followed by data in the group")]
    [DataRow("A===", DisplayName = "three padding characters")]
    [DataRow("AAAAAAQKAmh", DisplayName = "a body ending inside a group")]
    [DataRow("AAAAAAQKAg==", DisplayName = "a message cut short, decoding to a whole group of bytes")]
    public async Task ServeStreamAsync_GrpcWebTextBodyThatDoesNotDecode_IsInternalRequestMessageDidNotParse(string body)
    {
        var client = new GrpcHttp2TestFrames();

        var (fields, _, _, _) = await CallAsync(
            Handler(),
            client.Request(1, "POST", EchoPath, endStream: false, ("content-type", "application/grpc-web-text")),
            Data(1, Encoding.ASCII.GetBytes(body), endStream: true));

        Assert.AreEqual(
            ":status: 200\ncontent-type: application/grpc-web-text\ngrpc-status: 13\ngrpc-message: request message did not parse\n" + AcceptEncoding,
            Text(fields));
    }

    [TestMethod]
    public async Task ServeStreamAsync_GrpcWebTextBodyPastThreeQuartersOfTheCallLimit_IsResourceExhaustedCallLargerThanTheLimit()
    {
        var client = new GrpcHttp2TestFrames();
        var context = Context() with { Limits = ExchangeLimits.Default with { MaxUploadBytes = 3 } };

        // 3 decoded bytes may be 4 characters; 8 characters are past that, whatever they decode to.
        var (fields, _, _, _) = await CallAsync(
            Handler(context: context),
            client.Request(1, "POST", EchoPath, endStream: false, ("content-type", "application/grpc-web-text")),
            Data(1, Encoding.ASCII.GetBytes("AAAAAAAA"), endStream: true));

        Assert.AreEqual(
            ":status: 200\ncontent-type: application/grpc-web-text\ngrpc-status: 8\ngrpc-message: call larger than the limit\n" + AcceptEncoding,
            Text(fields));
    }

    [TestMethod]
    public async Task ServeStreamAsync_ShutdownAfterAGrpcWebReply_ResetsTheStreamCancel()
    {
        var client = new GrpcHttp2TestFrames();
        var connection = new InMemoryConnection(
            [(byte[])[.. Start, .. client.Request(1, "POST", ChatPath, endStream: false, ("content-type", "application/grpc-web+proto")), .. Data(1, Message(Hi), endStream: false)]],
            peerHalfClosesWhenExhausted: false);
        using var shutdown = CancellationTokenSource.CreateLinkedTokenSource(TestContext.CancellationToken);
        var context = Context() with { CancellationToken = shutdown.Token, ShutdownToken = shutdown.Token };
        var serving = new Http2ConnectionServer(Handler(context: context), context, connection).ServeAsync();

        while (Response(connection.WrittenBytes, 1).Body.Length == 0)
        {
            await Task.Delay(TimeSpan.FromMilliseconds(5), TestContext.CancellationToken);
        }

        await shutdown.CancelAsync();
        await Assert.ThrowsAsync<OperationCanceledException>(() => serving);

        var (fields, body, ended, resetCode) = Response(connection.WrittenBytes, 1);
        Assert.AreEqual(":status: 200\ncontent-type: application/grpc-web+proto\n" + AcceptEncoding, Text(fields));
        CollectionAssert.AreEqual(Message(Hi), body);
        Assert.IsFalse(ended);
        Assert.AreEqual(0x8u, resetCode);
    }

    private async Task<(IReadOnlyList<Hpack.HpackHeaderField> Fields, byte[] Body, bool Ended, uint? ResetCode)> CallAsync(GrpcStreamHandler handler, params byte[][] frames)
    {
        var connection = new InMemoryConnection([(byte[])[.. Start, .. frames.SelectMany(frame => frame)]]);

        await new Http2ConnectionServer(handler, Context(), connection).ServeAsync();

        return Response(connection.WrittenBytes, 1);
    }

    private GrpcStreamHandler Handler(ExchangeContext? context = null, RecordingExchangeLog? log = null)
    {
        var exchange = (context ?? Context()) with { Log = log ?? new RecordingExchangeLog() };
        return new GrpcStreamHandler([EchoService.Service], UnitTestHttpAuthenticationSession.ProceedingEveryRequest, exchange);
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
