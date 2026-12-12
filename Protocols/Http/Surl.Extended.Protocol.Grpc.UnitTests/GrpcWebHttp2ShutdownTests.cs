using System.Net;
using System.Text;
using Surl.Http2;
using Surl.Protocol.Abstractions;
using static Surl.Extended.Protocol.Grpc.GrpcHttp2TestFrames;

namespace Surl.Extended.Protocol.Grpc;

/// <summary>
/// A gRPC-Web call over HTTP/2 still open when the exchange is cancelled after its reply (ADR-0116
/// amendment 2, BL-2877): it ends with the <c>UNAVAILABLE</c> trailers frame as a last <c>DATA</c> frame
/// ending the stream, before the connection's <c>GOAWAY</c>, or with <c>RST_STREAM</c> <c>CANCEL</c> when the
/// client's windows cannot hold that frame. The service is the test's own, so it waits exactly where needed.
/// </summary>
[TestClass]
public sealed class GrpcWebHttp2ShutdownTests
{
    private const string Reply = "content-type: application/grpc-web";
    private static readonly byte[] Hi = [0x0A, 0x02, 0x68, 0x69];

    // 0x80, length 0x35 = 53 ("grpc-status: 14\r\n" is 17 bytes, "grpc-message: server shutting down\r\n" 36).
    private static readonly byte[] UnavailableTrailersFrame =
    [
        0x80, 0x00, 0x00, 0x00, 0x35,
        .. Encoding.ASCII.GetBytes("grpc-status: 14\r\ngrpc-message: server shutting down\r\n"),
    ];

    public TestContext TestContext { get; set; } = null!;

    [TestMethod]
    public async Task ServeStreamAsync_ShutdownAfterAGrpcWebReply_EndsWithTheUnavailableTrailersFrameThenTheGoAway()
    {
        var written = await ShutDownAsync("application/grpc-web+proto", Message(Hi), Start);

        var (fields, body, ended, resetCode) = Response(written, 1);
        Assert.StartsWith(":status: 200\n" + Reply + "+proto", Text(fields));
        CollectionAssert.AreEqual((byte[])[.. Message(Hi), .. UnavailableTrailersFrame], body);
        Assert.IsTrue(ended);
        Assert.IsNull(resetCode);
        CollectionAssert.AreEqual(GoAwayNoError(1), written[^GoAwayNoError(1).Length..]);
    }

    [TestMethod]
    public async Task ServeStreamAsync_ShutdownAfterAGrpcWebTextReply_EndsWithTheBase64TrailersFrame()
    {
        var requestBody = Encoding.ASCII.GetBytes(Convert.ToBase64String(Message(Hi)));

        var written = await ShutDownAsync("application/grpc-web-text+proto", requestBody, Start);

        var (_, body, ended, _) = Response(written, 1);
        Assert.AreEqual(Convert.ToBase64String(Message(Hi)) + Convert.ToBase64String(UnavailableTrailersFrame), Encoding.ASCII.GetString(body));
        Assert.IsTrue(ended);
    }

    // The client's SETTINGS_INITIAL_WINDOW_SIZE 9 is exactly the reply's 9 bytes, so no window is left for the frame.
    [TestMethod]
    public async Task ServeStreamAsync_ShutdownAfterAGrpcWebReplyWithNoWindowLeft_ResetsTheStreamCancelThenTheGoAway()
    {
        var written = await ShutDownAsync("application/grpc-web+proto", Message(Hi), Frame(SettingsType, 0, 0, [0x00, 0x04, 0x00, 0x00, 0x00, 0x09]));

        var (_, body, ended, resetCode) = Response(written, 1);
        CollectionAssert.AreEqual(Message(Hi), body);
        Assert.IsFalse(ended);
        Assert.AreEqual(0x8u, resetCode);
        CollectionAssert.AreEqual(GoAwayNoError(1), written[^GoAwayNoError(1).Length..]);
    }

    private static byte[] GoAwayNoError(int lastStreamId) =>
        Frame(0x7, 0, 0, [0, 0, 0, (byte)lastStreamId, 0, 0, 0, 0]);

    // Serves one call that replies "hi", signals, then waits; shuts down once it waits; returns every byte written.
    private async Task<byte[]> ShutDownAsync(string contentType, byte[] requestBody, byte[] settings)
    {
        var started = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var service = new GrpcService("surl.test.Shutdown",
        [
            new GrpcMethod("Wait", false, true, async (call, token) =>
            {
                await call.WriteReplyAsync(Hi);
                started.SetResult();
                await Task.Delay(Timeout.InfiniteTimeSpan, token);
                return GrpcStatus.Ok;
            }),
        ]);
        using var shutdown = CancellationTokenSource.CreateLinkedTokenSource(TestContext.CancellationToken);
        var context = new ExchangeContext(
            1,
            new ListenUrl("grpc", "127.0.0.1", 80).WithBoundPort(80),
            new IPEndPoint(IPAddress.Loopback, 80),
            new IPEndPoint(IPAddress.Loopback, 50000),
            new RecordingExchangeLog(),
            new ShortTimersOnlyTimeProvider(),
            shutdown.Token)
        {
            ShutdownToken = shutdown.Token,
        };
        var client = new GrpcHttp2TestFrames();
        var connection = new InMemoryConnection(
            [(byte[])[.. settings, .. client.Request(1, "POST", "/surl.test.Shutdown/Wait", endStream: false, ("content-type", contentType)), .. Data(1, requestBody, endStream: true)]],
            peerHalfClosesWhenExhausted: false);
        var handler = new GrpcStreamHandler([service], UnitTestHttpAuthenticationSession.ProceedingEveryRequest, context);
        var serving = new Http2ConnectionServer(handler, context, connection).ServeAsync();

        await started.Task.WaitAsync(TestContext.CancellationToken);
        await shutdown.CancelAsync();
        await Assert.ThrowsAsync<OperationCanceledException>(() => serving);

        return connection.WrittenBytes;
    }
}
