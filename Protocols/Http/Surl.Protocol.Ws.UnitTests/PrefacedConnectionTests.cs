using Surl.Protocol.Abstractions;

namespace Surl.Protocol.Ws;

/// <summary>A connection whose first bytes were already read to tell the HTTP/2 preface from an HTTP/1.1 request.</summary>
[TestClass]
public sealed class PrefacedConnectionTests
{
    public TestContext TestContext { get; set; } = null!;

    [TestMethod]
    public async Task ReadAsync_ReturnsTheBytesAlreadyReadFirst_ThenTheConnectionsOwn()
    {
        var inner = new InMemoryConnection(["tail"u8.ToArray()]);
        var connection = new PrefacedConnection(inner, "head"u8.ToArray());
        var buffer = new byte[3];

        var first = await connection.ReadAsync(buffer, TestContext.CancellationToken);
        var second = await connection.ReadAsync(buffer, TestContext.CancellationToken);
        var third = await connection.ReadAsync(buffer, TestContext.CancellationToken);

        Assert.AreEqual(3, first);
        Assert.AreEqual(1, second);
        Assert.AreEqual(3, third);
    }

    [TestMethod]
    public async Task ReadAsync_EmptyBuffer_GoesToTheConnection()
    {
        var connection = new PrefacedConnection(new InMemoryConnection(["tail"u8.ToArray()]), "head"u8.ToArray());

        var failure = await Assert.ThrowsExactlyAsync<ArgumentException>(async () => await connection.ReadAsync(Memory<byte>.Empty, TestContext.CancellationToken));

        Assert.Contains("at least one byte", failure.Message);
    }

    [TestMethod]
    public async Task EverythingElse_IsTheConnectionsOwn()
    {
        var inner = new InMemoryConnection([]);
        var connection = new PrefacedConnection(inner, ReadOnlyMemory<byte>.Empty);

        var upgraded = await connection.UpgradeToTlsAsync(TestContext.CancellationToken);
        await connection.WriteAsync("x"u8.ToArray(), TestContext.CancellationToken);
        await connection.CompleteWritesAsync(TestContext.CancellationToken);
        var watched = await connection.WatchForPeerCloseAsync(16, TestContext.CancellationToken);
        connection.Abort();
        await connection.DisposeAsync();

        Assert.AreEqual("x"u8.ToArray().Length, inner.WrittenBytes.Length);
        Assert.IsTrue(inner.WritesCompleted);
        Assert.AreEqual(PeerWatchOutcome.PeerClosed, watched);
        Assert.AreSame(InMemoryConnection.DefaultUpgradeTlsSession, upgraded);
        Assert.IsTrue(inner.Aborted);
        Assert.IsTrue(inner.Disposed);
        Assert.AreSame(inner.LocalEndPoint, connection.LocalEndPoint);
        Assert.AreSame(inner.RemoteEndPoint, connection.RemoteEndPoint);
        Assert.AreSame(inner.TlsSession, connection.TlsSession);
    }
}
