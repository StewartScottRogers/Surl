using System.Text;
using Surl.Protocol.Abstractions;

namespace Surl.Api;

// BL-2760: a gRPC-Web call to a grpc:// server started through Surl.Api is answered with gRPC-Web frames, not the
// trailers-only grpc-status 12 a plain gRPC reply to a gRPC-Web request would be. The request bytes are written from the
// gRPC-Web protocol document (PROTOCOL-WEB): content-type application/grpc-web+proto, a message as one flag byte 0x00 and a
// 4-byte big-endian length, and the reply ends with a trailers frame whose flag byte is 0x80. The built-in service
// surl.test.Echo answers; no method needs seeding. The call is made over HTTP/1.1 on the fake connection.
public sealed partial class SurlServerTests
{
    // The protobuf message EchoRequest { message = "hi" } (field 1, length 2), framed: flag 0, length 4.
    private static readonly byte[] GrpcWebEchoRequestFrame = [0x00, 0x00, 0x00, 0x00, 0x04, 0x0A, 0x02, 0x68, 0x69];

    // "grpc-status: 0\r\n" is 16 bytes: the trailers frame is flag 0x80, length 16, then the text.
    private static readonly byte[] GrpcWebOkTrailersFrame = [0x80, 0x00, 0x00, 0x00, 0x10, .. "grpc-status: 0\r\n"u8];

    [TestMethod]
    public async Task GrpcWebCall_UnaryEchoWithExtensionsOn_IsAnsweredWithTheMessageFrameAndAGrpcStatusZeroTrailersFrame()
    {
        var body = GrpcWebEchoRequestFrame;
        var request = Encoding.ASCII.GetBytes(
            $"POST /surl.test.Echo/Echo HTTP/1.1\r\nHost: 127.0.0.1:{FakeListenerFactory.BoundPort}\r\n"
            + $"Content-Type: application/grpc-web+proto\r\nAccept: application/grpc-web+proto\r\nContent-Length: {body.Length}\r\n\r\n");
        var connection = new FakeConnection([.. request, .. body]);
        var seams = new ApiTestSeams(new FakeListenerFactory { ConnectionToAccept = connection });
        var options = ApiTestSeams.Options("grpc://127.0.0.1:0");
        options.AreExtensionsTurnedOn = true;
        options.AllowAnonymous = true;
        options.RecordExchanges = true;

        await using var server = await SurlServer.StartAsync(options, seams.Host, TestContext.CancellationToken);
        await connection.Disposed.WaitAsync(ExchangeTimeLimit, TestContext.CancellationToken);
        var ended = await server.WaitForEventAsync(
            new SurlEventQuery { Kind = SurlEventKind.ExchangeEnded }, ExchangeTimeLimit, TestContext.CancellationToken);

        var written = connection.WrittenToClient;
        var text = Encoding.Latin1.GetString(written);
        StringAssert.StartsWith(text, "HTTP/1.1 200 OK\r\ncontent-type: application/grpc-web+proto\r\n");
        Assert.DoesNotContain("grpc-status: 12", text.Split("\r\n\r\n")[0]);
        // The reply message is the same protobuf message, framed; the trailers frame follows it in its own chunk.
        byte[] messageChunk = [.. "9\r\n"u8, .. GrpcWebEchoRequestFrame, .. "\r\n"u8];
        byte[] trailersChunk = [.. "15\r\n"u8, .. GrpcWebOkTrailersFrame, .. "\r\n"u8];
        var bodyStart = text.IndexOf("\r\n\r\n", StringComparison.Ordinal) + 4;
        CollectionAssert.AreEqual((byte[])[.. messageChunk, .. trailersChunk, .. "0\r\n\r\n"u8], written[bodyStart..]);
        var record = server.Exchanges.Single();
        CollectionAssert.AreEqual(written, record.Sent);
        Assert.AreEqual(record.Sent.Length, ((ExchangeEndedEvent)ended).SentByteCount);
        var started = server.FindEvents(new SurlEventQuery { Kind = SurlEventKind.ExchangeStarted }).Cast<ExchangeStartedEvent>().Single();
        Assert.AreEqual("grpc", started.Scheme);
    }
}
