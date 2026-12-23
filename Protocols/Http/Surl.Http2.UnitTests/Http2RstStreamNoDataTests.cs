using System.Net;
using Surl.Protocol.Abstractions;

namespace Surl.Http2;

/// <summary>After an <c>RST_STREAM</c> no <c>DATA</c> is sent on its stream, however much window is open (RFC 9113 section 5.1; BL-2970).</summary>
[TestClass]
public sealed class Http2RstStreamNoDataTests
{
    public TestContext TestContext { get; set; } = null!;

    private CancellationToken Token => TestContext.CancellationToken;

    [TestMethod]
    public async Task ResponseBody_AfterTheClientsRstStream_WritesNoDataAndThrows()
    {
        var test = NewStream();
        await using var body = test.Stream.CreateResponseBodyStream(2);
        test.ReceiveRstStream();

        await Assert.ThrowsExactlyAsync<OperationCanceledException>(async () => await body.WriteAsync("hi"u8.ToArray(), Token));

        Assert.IsTrue(test.Stream.IsClosedByRstStream);
        Assert.IsTrue(((Http2DataStream)body).HasFailedWrite);
        Assert.IsEmpty(test.Connection.WrittenBytes);
    }

    [TestMethod]
    public async Task EmptyEndStream_AfterTheClientsRstStreamFollowingItsEndStream_WritesNothingAndThrows()
    {
        var test = NewStream();
        test.End();
        test.ReceiveRstStream();

        await Assert.ThrowsExactlyAsync<OperationCanceledException>(() => test.Stream.WriteDataAsync(ReadOnlyMemory<byte>.Empty, endStream: true));

        Assert.IsFalse(test.Stream.HasRequestBodyEndedEarly);
        Assert.IsEmpty(test.Connection.WrittenBytes);
    }

    [TestMethod]
    public async Task FarewellData_AfterTheClientsRstStream_IsNotWritten()
    {
        var test = NewStream();
        test.ReceiveRstStream();

        Assert.IsFalse(await test.Stream.TryWriteFarewellDataAsync("bye"u8.ToArray()));

        Assert.IsEmpty(test.Connection.WrittenBytes);
    }

    [TestMethod]
    public async Task ResponseData_AfterTheServersOwnReset_FollowsTheRstStreamWithNoData()
    {
        var test = NewStream();
        await test.Stream.ResetAsync(Http2ErrorCode.Cancel, "the test");

        await Assert.ThrowsExactlyAsync<OperationCanceledException>(() => test.Stream.WriteDataAsync("hi"u8.ToArray(), endStream: true));

        Assert.IsInstanceOfType<Http2RstStreamFrame>(Http2TestClient.Frames(test.Connection.WrittenBytes).Single());
    }

    [TestMethod]
    public async Task Connection_WhenAStreamsBodyIsRefused_GivesTheConnectionWindowBack()
    {
        var windows = new Http2SendWindows();
        windows.OpenStream(1);
        windows.OpenStream(3);
        var connection = new InMemoryConnection([]);
        var body = new Http2DataStream(new Http2FrameWriter(connection), windows, 1, long.MaxValue, Token, Token, () => true);

        await Assert.ThrowsExactlyAsync<OperationCanceledException>(async () => await body.WriteAsync(new byte[1000], Token));

        Assert.IsTrue(windows.TryTake(3, Http2SendWindows.DefaultInitialWindowSize));
        Assert.IsEmpty(connection.WrittenBytes);
    }

    // Any handler's response, not only a tunnel's: the connection server takes the RST_STREAM and the PING behind it,
    // then the handler writes its body with the whole window still open.
    [TestMethod]
    public async Task ConnectionServer_HandlerWritingAfterTheClientsRstStream_SendsNoData()
    {
        var client = new Http2TestClient();
        var connection = new InMemoryConnection(
        [
            Http2TestClient.Concat(
                Http2TestClient.Start()[Http2TestClient.Preface.Length..],
                client.Get(1, "/"),
                Http2TestClient.Frame(new Http2RstStreamFrame(1, Http2ErrorCode.Cancel)),
                Http2TestClient.Frame(new Http2PingFrame(false, 2970))),
        ]);
        var handler = new BodyAfterThePingHandler(connection);
        var context = new ExchangeContext(
            1,
            new ListenUrl("http", "127.0.0.1", 18050).WithBoundPort(18050),
            new IPEndPoint(IPAddress.Loopback, 18050),
            new IPEndPoint(IPAddress.Loopback, 50000),
            new RecordingExchangeLog(),
            TimeProvider.System,
            Token);

        await new Http2ConnectionServer(handler, context, connection).ServeAsync().WaitAsync(TimeSpan.FromSeconds(30), Token);

        Assert.IsInstanceOfType<OperationCanceledException>(handler.Refusal);
        Assert.IsEmpty(Http2TestClient.Frames(connection.WrittenBytes).OfType<Http2DataFrame>().ToList());
    }

    private Http2TestStream NewStream() => new(Http2TestStream.Get(), isBodyAnnounced: true, Token);

    private sealed class BodyAfterThePingHandler(InMemoryConnection connection) : IHttp2StreamHandler
    {
        public Exception? Refusal { get; private set; }

        public async Task ServeStreamAsync(Http2RequestStream stream, CancellationToken cancellationToken)
        {
            var deadline = DateTime.UtcNow + TimeSpan.FromSeconds(10);
            while (!Http2TestClient.Frames(connection.WrittenBytes).OfType<Http2PingFrame>().Any() && DateTime.UtcNow < deadline)
            {
                await Task.Delay(TimeSpan.FromMilliseconds(1), CancellationToken.None);
            }

            Refusal = await Assert.ThrowsExactlyAsync<OperationCanceledException>(() => stream.WriteDataAsync("hi"u8.ToArray(), endStream: true));
        }
    }
}
