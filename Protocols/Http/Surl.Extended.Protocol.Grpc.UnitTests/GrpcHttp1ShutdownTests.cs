using System.Net;
using System.Text;
using Surl.Protocol.Abstractions;

namespace Surl.Extended.Protocol.Grpc;

/// <summary>
/// A gRPC-Web call over HTTP/1.1 still open when the exchange is cancelled (ADR-0116 amendment 2, decision
/// 13): a call with no reply yet ends Trailers-Only <c>UNAVAILABLE</c>, one that has replied ends with its
/// trailers frame as the last chunk, and one cut off mid-write has the connection closed. The calls are a
/// service of the test's own, so each waits exactly where the test needs it to.
/// </summary>
[TestClass]
public sealed class GrpcHttp1ShutdownTests
{
    private static readonly byte[] Hi = [0x0A, 0x02, 0x68, 0x69];

    public TestContext TestContext { get; set; } = null!;

    [TestMethod]
    public async Task ServeAsync_ShutdownBeforeAnyReply_IsTrailersOnlyUnavailableServerShuttingDown()
    {
        var (connection, started, shutdown, serving) = Start("Wait", reply: false);

        await started.Task.WaitAsync(TestContext.CancellationToken);
        await shutdown.CancelAsync();
        await serving.WaitAsync(TimeSpan.FromSeconds(30), TestContext.CancellationToken);

        Assert.AreEqual(
            "HTTP/1.1 200 OK\r\ncontent-type: application/grpc-web+proto\r\ngrpc-status: 14\r\ngrpc-message: server shutting down\r\n"
                + "grpc-accept-encoding: identity,deflate,gzip\r\nContent-Length: 0\r\n\r\n",
            Encoding.Latin1.GetString(connection.WrittenBytes));
    }

    [TestMethod]
    public async Task ServeAsync_ShutdownAfterAReply_EndsWithTheUnavailableTrailersFrameAsTheLastChunk()
    {
        var (connection, started, shutdown, serving) = Start("Wait", reply: true);

        await started.Task.WaitAsync(TestContext.CancellationToken);
        await shutdown.CancelAsync();
        await serving.WaitAsync(TimeSpan.FromSeconds(30), TestContext.CancellationToken);

        // "grpc-status: 14\r\n" is 17 bytes and "grpc-message: server shutting down\r\n" is 36: the block is 53 = 0x35.
        var trailers = "\u0080\0\0\05grpc-status: 14\r\ngrpc-message: server shutting down\r\n";
        Assert.AreEqual(
            "HTTP/1.1 200 OK\r\ncontent-type: application/grpc-web+proto\r\ngrpc-accept-encoding: identity,deflate,gzip\r\nTransfer-Encoding: chunked\r\n\r\n"
                + "9\r\n\0\0\0\0\u0004\n\u0002hi\r\n"
                + "3a\r\n" + trailers + "\r\n0\r\n\r\n",
            Encoding.Latin1.GetString(connection.WrittenBytes));
    }

    [TestMethod]
    public async Task ServeAsync_ShutdownWhileAReplyIsBeingWritten_ClosesTheConnectionWithNothingWritten()
    {
        var (connection, started, shutdown, serving) = Start("Late", reply: false);

        await started.Task.WaitAsync(TestContext.CancellationToken);
        await shutdown.CancelAsync();
        Release.TrySetResult();
        await serving.WaitAsync(TimeSpan.FromSeconds(30), TestContext.CancellationToken);

        Assert.IsEmpty(connection.WrittenBytes);
        Assert.IsTrue(connection.Aborted);
    }

    private TaskCompletionSource Release { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

    // Serves one call to the test's method on an HTTP/1.1 connection that stays open for it.
    private (InMemoryConnection Connection, TaskCompletionSource Started, CancellationTokenSource Shutdown, Task Serving) Start(string method, bool reply)
    {
        var started = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var shutdown = CancellationTokenSource.CreateLinkedTokenSource(TestContext.CancellationToken);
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
        var service = new GrpcService("surl.test.Shutdown",
        [
            new GrpcMethod("Wait", false, true, async (call, token) =>
            {
                if (reply)
                {
                    await call.WriteReplyAsync(Hi);
                }

                started.SetResult();
                await Task.Delay(Timeout.InfiniteTimeSpan, token);
                return GrpcStatus.Ok;
            }),
            new GrpcMethod("Late", false, true, async (call, token) =>
            {
                started.SetResult();
                await Release.Task;
                await call.WriteReplyAsync(Hi);
                return GrpcStatus.Ok;
            }),
        ]);
        var handler = new GrpcStreamHandler([service], UnitTestHttpAuthenticationSession.ProceedingEveryRequest, context);
        var body = GrpcHttp2TestFrames.Message(Hi);
        var request = Encoding.ASCII.GetBytes($"POST /surl.test.Shutdown/{method} HTTP/1.1\r\nHost: x\r\nContent-Type: application/grpc-web+proto\r\nContent-Length: {body.Length}\r\n\r\n");
        var connection = new InMemoryConnection([(byte[])[.. request, .. body]], peerHalfClosesWhenExhausted: false);

        return (connection, started, shutdown, new GrpcHttp1Connection(handler, context, connection, ReadOnlyMemory<byte>.Empty).ServeAsync());
    }
}
