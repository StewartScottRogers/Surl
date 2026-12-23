using Surl.Http2;

namespace Surl.Protocol.Ws;

/// <summary>The <c>DATA</c> of an extended <c>CONNECT</c> stream as the bytes a WebSocket session reads and writes (RFC 8441 section 5).</summary>
[TestClass]
public sealed class Http2StreamWebSocketTransportTests
{
    public TestContext TestContext { get; set; } = null!;

    [TestMethod]
    public async Task ReadAsync_PieceLargerThanTheBuffer_IsReturnedInPartsThenEndsAtZero()
    {
        var test = NewStream();
        var transport = new Http2StreamWebSocketTransport(test.Stream);
        test.Receive("abcde");
        test.End();
        var buffer = new byte[3];

        var first = await transport.ReadAsync(buffer, TestContext.CancellationToken);
        var second = await transport.ReadAsync(buffer, TestContext.CancellationToken);
        var third = await transport.ReadAsync(buffer, TestContext.CancellationToken);

        Assert.AreEqual(3, first);
        Assert.AreEqual(2, second);
        Assert.AreEqual(0, third);
        Assert.AreEqual("de", System.Text.Encoding.ASCII.GetString(buffer, 0, second));
    }

    [TestMethod]
    public async Task ReadAsync_EmptyPiece_IsSkipped()
    {
        var test = NewStream();
        var transport = new Http2StreamWebSocketTransport(test.Stream);
        test.Receive([]);
        test.Receive("x");
        test.End();

        var read = await transport.ReadAsync(new byte[4], TestContext.CancellationToken);

        Assert.AreEqual(1, read);
    }

    [TestMethod]
    public async Task WriteAsync_WritesDataWithoutEndingTheStream()
    {
        var test = NewStream();
        var transport = new Http2StreamWebSocketTransport(test.Stream);

        await transport.WriteAsync("hi"u8.ToArray(), TestContext.CancellationToken);

        var response = Http2TestClient.Responses(test.Connection.WrittenBytes)[1];
        Assert.AreEqual("hi", response.BodyText);
        Assert.IsFalse(response.EndedOnData);
        Assert.IsFalse(transport.HasEndedServerHalf);
    }

    [TestMethod]
    public async Task CompleteWritesAsync_EndsTheStreamWithAnEmptyData()
    {
        var test = NewStream();
        var transport = new Http2StreamWebSocketTransport(test.Stream);

        await transport.CompleteWritesAsync(TestContext.CancellationToken);

        Assert.IsTrue(Http2TestClient.Responses(test.Connection.WrittenBytes)[1].EndedOnData);
        Assert.IsTrue(transport.HasEndedServerHalf);
    }

    [TestMethod]
    public async Task CompleteWritesAsync_AfterTheClientAbandonedTheStream_WritesNothing()
    {
        var test = NewStream();
        var transport = new Http2StreamWebSocketTransport(test.Stream);
        test.Abandon();

        await transport.CompleteWritesAsync(TestContext.CancellationToken);

        Assert.IsEmpty(test.Connection.WrittenBytes);
        Assert.IsFalse(transport.HasEndedServerHalf);
    }

    [TestMethod]
    public async Task Writes_WithACancelledToken_Throw()
    {
        var test = NewStream();
        var transport = new Http2StreamWebSocketTransport(test.Stream);
        using var cancelled = new CancellationTokenSource();
        await cancelled.CancelAsync();

        await Assert.ThrowsExactlyAsync<OperationCanceledException>(async () => await transport.WriteAsync(new byte[1], cancelled.Token));
        await Assert.ThrowsExactlyAsync<OperationCanceledException>(async () => await transport.CompleteWritesAsync(cancelled.Token));
    }

    [TestMethod]
    public async Task WriteAsync_AfterTheExchangeWasCancelled_IsOneDataFrameEndingTheStream_AndCompleteWritesAddsNothing()
    {
        using var exchange = new CancellationTokenSource();
        var test = new Http2TestStream(Http2TestStream.Get(), isBodyAnnounced: true, exchange.Token);
        var transport = new Http2StreamWebSocketTransport(test.Stream);
        await exchange.CancelAsync();

        await transport.WriteAsync("bye"u8.ToArray(), TestContext.CancellationToken);
        await transport.CompleteWritesAsync(TestContext.CancellationToken);

        var response = Http2TestClient.Responses(test.Connection.WrittenBytes)[1];
        Assert.AreEqual("bye", response.BodyText);
        Assert.IsTrue(response.EndedOnData);
        Assert.HasCount(1, Http2TestClient.Frames(test.Connection.WrittenBytes).OfType<Http2DataFrame>().ToArray());
        Assert.IsTrue(transport.HasEndedServerHalf);
    }

    [TestMethod]
    public async Task WriteAsync_AfterTheExchangeWasCancelled_WindowTooSmall_ResetsTheStreamCancelAndThrows()
    {
        using var exchange = new CancellationTokenSource();
        var test = new Http2TestStream(Http2TestStream.Get(), isBodyAnnounced: true, exchange.Token, initialWindowSize: 2);
        var transport = new Http2StreamWebSocketTransport(test.Stream);
        await exchange.CancelAsync();

        await Assert.ThrowsExactlyAsync<OperationCanceledException>(async () => await transport.WriteAsync("bye"u8.ToArray(), TestContext.CancellationToken));

        var frames = Http2TestClient.Frames(test.Connection.WrittenBytes);
        Assert.IsFalse(frames.OfType<Http2DataFrame>().Any());
        Assert.IsTrue(frames.Single() is Http2RstStreamFrame { StreamId: 1, ErrorCode: Http2ErrorCode.Cancel });
        Assert.IsFalse(transport.HasEndedServerHalf);
    }

    [TestMethod]
    public async Task WriteAsync_AfterTheExchangeWasCancelled_ClientAbandonedTheStream_WritesNothing()
    {
        using var exchange = new CancellationTokenSource();
        var test = new Http2TestStream(Http2TestStream.Get(), isBodyAnnounced: true, exchange.Token);
        var transport = new Http2StreamWebSocketTransport(test.Stream);
        test.Abandon();
        await exchange.CancelAsync();

        await transport.WriteAsync("bye"u8.ToArray(), TestContext.CancellationToken);

        Assert.IsEmpty(test.Connection.WrittenBytes);
        Assert.IsFalse(transport.HasEndedServerHalf);
    }

    // BL-2970: after RST_STREAM nothing is written, though the window is open and even after the client's END_STREAM.
    [TestMethod]
    public async Task Writes_AfterTheClientsRstStream_AreNotTakenAndWriteNothing()
    {
        var test = NewStream();
        var transport = new Http2StreamWebSocketTransport(test.Stream);
        test.End();
        test.ReceiveRstStream();

        var taken = await transport.WriteAsync("hi"u8.ToArray(), TestContext.CancellationToken);
        await transport.CompleteWritesAsync(TestContext.CancellationToken);

        Assert.IsFalse(taken);
        Assert.IsEmpty(test.Connection.WrittenBytes);
    }

    [TestMethod]
    public async Task WriteAsync_WaitingForWindow_WhenTheClientResetsTheStream_IsNotTaken()
    {
        var test = new Http2TestStream(Http2TestStream.Get(), isBodyAnnounced: true, TestContext.CancellationToken, initialWindowSize: 2);
        var transport = new Http2StreamWebSocketTransport(test.Stream);

        var writing = transport.WriteAsync("bye"u8.ToArray(), TestContext.CancellationToken).AsTask();
        test.ReceiveRstStream();

        Assert.IsFalse(await writing);
    }

    [TestMethod]
    public async Task WriteAsync_AfterTheExchangeWasCancelled_ClientResetAfterItsEndStream_WritesNoDataAndNoReset()
    {
        using var exchange = new CancellationTokenSource();
        var test = new Http2TestStream(Http2TestStream.Get(), isBodyAnnounced: true, exchange.Token);
        var transport = new Http2StreamWebSocketTransport(test.Stream);
        test.End();
        test.ReceiveRstStream();
        await exchange.CancelAsync();

        var taken = await transport.WriteAsync("bye"u8.ToArray(), TestContext.CancellationToken);

        Assert.IsFalse(taken);
        Assert.IsEmpty(test.Connection.WrittenBytes);
    }

    // BL-2966: a write given up on must end, since the session's end waits for the delivery it is making.
    [TestMethod]
    public async Task WriteAsync_WaitingForWindow_EndsWhenItsTokenIsCancelled()
    {
        var test = new Http2TestStream(Http2TestStream.Get(), isBodyAnnounced: true, TestContext.CancellationToken, initialWindowSize: 2);
        var transport = new Http2StreamWebSocketTransport(test.Stream);
        using var writes = new CancellationTokenSource();

        var writing = transport.WriteAsync("bye"u8.ToArray(), writes.Token).AsTask();
        Assert.IsFalse(writing.IsCompleted);
        await writes.CancelAsync();

        await Assert.ThrowsAsync<OperationCanceledException>(() => writing);
    }

    [TestMethod]
    public async Task LingerAsync_HasNothingToWaitFor()
    {
        var transport = new Http2StreamWebSocketTransport(NewStream().Stream);

        await transport.LingerAsync(TestContext.CancellationToken);

        Assert.IsFalse(transport.HasEndedServerHalf);
    }

    private Http2TestStream NewStream() => new(Http2TestStream.Get(), isBodyAnnounced: true, TestContext.CancellationToken);
}
