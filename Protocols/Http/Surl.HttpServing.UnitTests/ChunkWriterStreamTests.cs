using Surl.Protocol.Abstractions;

namespace Surl.HttpServing;

[TestClass]
public sealed class ChunkWriterStreamTests
{
    public TestContext TestContext { get; set; } = null!;

    [TestMethod]
    public void Constructor_NullConnection_Throws()
    {
        Assert.ThrowsExactly<ArgumentNullException>(() => new ChunkWriterStream(null!));
    }

    [TestMethod]
    public void Capabilities_AreWriteOnly()
    {
        using var stream = new ChunkWriterStream(new InMemoryConnection([]).WriteAsync);

        Assert.IsFalse(stream.CanRead);
        Assert.IsFalse(stream.CanSeek);
        Assert.IsTrue(stream.CanWrite);
    }

    [TestMethod]
    public async Task WriteAsync_BothOverloads_HandTheBytesToTheConnection()
    {
        var connection = new InMemoryConnection([]);
        using var stream = new ChunkWriterStream(connection.WriteAsync);

        await stream.WriteAsync("ab"u8.ToArray().AsMemory(), TestContext.CancellationToken);
        await stream.WriteAsync("xcdx"u8.ToArray(), 1, 2, TestContext.CancellationToken);
        await stream.FlushAsync(TestContext.CancellationToken);
        stream.Flush();

        CollectionAssert.AreEqual("abcd"u8.ToArray(), connection.WrittenBytes);
    }

    [TestMethod]
    public async Task WriteAsync_ConnectionThrows_RethrowsAndRecordsTheFailedWrite()
    {
        using var stream = new ChunkWriterStream(new FailingWriteConnection([]).WriteAsync);

        await stream.WriteAsync("a"u8.ToArray(), TestContext.CancellationToken);
        Assert.IsFalse(stream.HasFailedWrite);
        await Assert.ThrowsExactlyAsync<IOException>(() => stream.WriteAsync("b"u8.ToArray(), TestContext.CancellationToken).AsTask());

        Assert.IsTrue(stream.HasFailedWrite);
    }

    [TestMethod]
    public void UnsupportedMembers_Throw()
    {
        using var stream = new ChunkWriterStream(new InMemoryConnection([]).WriteAsync);

        Assert.ThrowsExactly<NotSupportedException>(() => stream.Length);
        Assert.ThrowsExactly<NotSupportedException>(() => stream.Position);
        Assert.ThrowsExactly<NotSupportedException>(() => stream.Position = 0);
        Assert.ThrowsExactly<NotSupportedException>(() => stream.Write(new byte[1], 0, 1));
        Assert.ThrowsExactly<NotSupportedException>(() => stream.Read(new byte[1], 0, 1));
        Assert.ThrowsExactly<NotSupportedException>(() => stream.Seek(0, SeekOrigin.Begin));
        Assert.ThrowsExactly<NotSupportedException>(() => stream.SetLength(0));
    }
}
