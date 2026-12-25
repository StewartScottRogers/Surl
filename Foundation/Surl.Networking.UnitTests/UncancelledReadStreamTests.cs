using System.Net.Security;
using System.Text;

namespace Surl.Networking;

/// <summary>
/// <see cref="UncancelledReadStream"/> (BL-3011) over an in-memory duplex pipe, which counts the
/// reads cancelled on it.
/// </summary>
[TestClass]
public sealed class UncancelledReadStreamTests
{
    public TestContext TestContext { get; set; } = null!;

    [TestMethod]
    public async Task ReadAsync_AfterACancelledRead_GetsItsBytesWithoutTheInnerReadHavingBeenCancelled()
    {
        var (inner, peer) = InMemoryDuplexStream.CreatePair();
        await using var stream = new UncancelledReadStream(inner);
        using var cancellation = CancellationTokenSource.CreateLinkedTokenSource(TestContext.CancellationToken);
        var cancelled = stream.ReadAsync(new byte[8], cancellation.Token).AsTask();

        await cancellation.CancelAsync();
        await Assert.ThrowsAsync<OperationCanceledException>(() => cancelled);
        Assert.IsNotNull(stream.UnfinishedRead);
        await SendAsync(peer, "abcdef");

        Assert.AreEqual("abcd", await ReadTextAsync(stream, 4));
        Assert.IsNull(stream.UnfinishedRead);
        Assert.AreEqual("ef", await ReadTextAsync(stream, 4));
        Assert.AreEqual(0, inner.CancelledReadCount);
    }

    [TestMethod]
    public async Task ReadAsync_AlreadyCancelled_ReadsNothing()
    {
        var (inner, _) = InMemoryDuplexStream.CreatePair();
        await using var stream = new UncancelledReadStream(inner);

        await Assert.ThrowsExactlyAsync<OperationCanceledException>(
            () => stream.ReadAsync(new byte[8], new CancellationToken(true)).AsTask());

        Assert.IsNull(stream.UnfinishedRead);
    }

    [TestMethod]
    public async Task ReadAsync_AnEmptyBuffer_WaitsForAByteAndKeepsIt()
    {
        var (inner, peer) = InMemoryDuplexStream.CreatePair();
        await using var stream = new UncancelledReadStream(inner);
        var waiting = stream.ReadAsync(Memory<byte>.Empty, TestContext.CancellationToken).AsTask();
        Assert.IsFalse(waiting.IsCompleted);

        await SendAsync(peer, "ab");

        Assert.AreEqual(0, await waiting);
        Assert.AreEqual("a", await ReadTextAsync(stream, 8));
        Assert.AreEqual("b", await ReadTextAsync(stream, 8));
    }

    [TestMethod]
    public async Task ReadAsync_PeerHalfClosed_Returns0()
    {
        var (inner, peer) = InMemoryDuplexStream.CreatePair();
        await using var stream = new UncancelledReadStream(inner);
        peer.CompleteWrites();

        var count = await stream.ReadAsync(new byte[8], 0, 8, TestContext.CancellationToken);

        Assert.AreEqual(0, count);
    }

    [TestMethod]
    public async Task ReadAsync_AFailedRead_FailsEveryLaterReadToo()
    {
        var (inner, _) = InMemoryDuplexStream.CreatePair();
        var stream = new UncancelledReadStream(inner);
        var reading = stream.ReadAsync(new byte[8], TestContext.CancellationToken).AsTask();

        await inner.DisposeAsync();

        await Assert.ThrowsExactlyAsync<ObjectDisposedException>(() => reading);
        await Assert.ThrowsExactlyAsync<ObjectDisposedException>(
            () => stream.ReadAsync(new byte[8], TestContext.CancellationToken).AsTask());
    }

    [TestMethod]
    public async Task Read_TakesKeptBytesAndRefusesWhileAReadIsUnfinished()
    {
        var (inner, peer) = InMemoryDuplexStream.CreatePair();
        await using var stream = new UncancelledReadStream(inner);
        var buffer = new byte[8];

        var reading = stream.ReadAsync(new byte[1], TestContext.CancellationToken).AsTask();
        Assert.ThrowsExactly<NotSupportedException>(() => stream.Read(buffer, 0, 8));
        await SendAsync(peer, "a");
        await reading;

        // The pipe refuses a synchronous read, which shows the call reached it.
        Assert.ThrowsExactly<NotSupportedException>(() => stream.Read(buffer, 0, 8));
        await SendAsync(peer, "bc");
        Assert.AreEqual(0, await stream.ReadAsync(Memory<byte>.Empty, TestContext.CancellationToken));
        Assert.AreEqual(1, stream.Read(buffer, 0, 8));
        Assert.AreEqual((byte)'b', buffer[0]);
    }

    [TestMethod]
    public async Task WritesAndFlushes_GoStraightToTheInnerStream()
    {
        var (inner, peer) = InMemoryDuplexStream.CreatePair();
        await using var stream = new UncancelledReadStream(inner);

        stream.Write("a"u8.ToArray(), 0, 1);
        await stream.WriteAsync("b"u8.ToArray(), TestContext.CancellationToken);
        await stream.WriteAsync("c"u8.ToArray(), 0, 1, TestContext.CancellationToken);
        stream.Flush();
        await stream.FlushAsync(TestContext.CancellationToken);

        var received = new byte[3];
        await peer.ReadExactlyAsync(received, TestContext.CancellationToken);
        Assert.AreEqual("abc", Encoding.ASCII.GetString(received));
    }

    [TestMethod]
    public void Stream_CanReadAndWriteButNotSeek()
    {
        var (inner, _) = InMemoryDuplexStream.CreatePair();
        using var stream = new UncancelledReadStream(inner);

        Assert.AreSame(inner, stream.Inner);
        Assert.IsTrue(stream.CanRead);
        Assert.IsTrue(stream.CanWrite);
        Assert.IsFalse(stream.CanSeek);
        Assert.ThrowsExactly<NotSupportedException>(() => stream.Length);
        Assert.ThrowsExactly<NotSupportedException>(() => stream.Position);
        Assert.ThrowsExactly<NotSupportedException>(() => stream.Position = 0);
        Assert.ThrowsExactly<NotSupportedException>(() => stream.Seek(0, SeekOrigin.Begin));
        Assert.ThrowsExactly<NotSupportedException>(() => stream.SetLength(0));
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public async Task Dispose_DisposesTheInnerStreamOnce(bool asynchronously)
    {
        var (inner, _) = InMemoryDuplexStream.CreatePair();
        var stream = new UncancelledReadStream(inner);

        if (asynchronously)
        {
            await stream.DisposeAsync();
        }
        else
        {
            stream.Dispose();
        }

        Assert.AreEqual(1, inner.DisposeCount);
    }

    [TestMethod]
    public void Around_AnSslStreamIsWrappedAndAnyOtherStreamIsNot()
    {
        var (inner, _) = InMemoryDuplexStream.CreatePair();
        using var sslStream = new SslStream(inner);

        Assert.IsInstanceOfType<UncancelledReadStream>(UncancelledReadStream.Around(sslStream));
        Assert.AreSame(Stream.Null, UncancelledReadStream.Around(Stream.Null));
    }

    private async Task SendAsync(Stream peer, string text) =>
        await peer.WriteAsync(Encoding.ASCII.GetBytes(text), TestContext.CancellationToken);

    private async Task<string> ReadTextAsync(Stream stream, int length)
    {
        var buffer = new byte[length];
        var count = await stream.ReadAsync(buffer, TestContext.CancellationToken);

        return Encoding.ASCII.GetString(buffer, 0, count);
    }
}
