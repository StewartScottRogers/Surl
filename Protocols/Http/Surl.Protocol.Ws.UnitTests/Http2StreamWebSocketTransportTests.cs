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
    public async Task LingerAsync_HasNothingToWaitFor()
    {
        var transport = new Http2StreamWebSocketTransport(NewStream().Stream);

        await transport.LingerAsync(TestContext.CancellationToken);

        Assert.IsFalse(transport.HasEndedServerHalf);
    }

    private Http2TestStream NewStream() => new(Http2TestStream.Get(), isBodyAnnounced: true, TestContext.CancellationToken);
}
