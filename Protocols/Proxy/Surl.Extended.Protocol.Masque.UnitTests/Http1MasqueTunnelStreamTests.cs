using Surl.Http3;
using Surl.HttpMessage;
using Surl.Protocol.Abstractions;

namespace Surl.Extended.Protocol.Masque;

/// <summary>The Capsule Protocol on an upgraded HTTP/1.1 connection (RFC 9297 section 3.2).</summary>
[TestClass]
public sealed class Http1MasqueTunnelStreamTests
{
    public TestContext TestContext { get; set; } = null!;

    private CancellationToken Token => TestContext.CancellationToken;

    private static (Http1MasqueTunnelStream Stream, InMemoryConnection Connection) Open(params byte[][] chunks)
    {
        var connection = new InMemoryConnection([.. chunks.Select(chunk => (ReadOnlyMemory<byte>)chunk)]);
        return (new Http1MasqueTunnelStream(connection, new HttpConnectionReader(connection, 0)), connection);
    }

    [TestMethod]
    public async Task ReadCapsuleAsync_CapsuleSplitAcrossReads_IsAssembled()
    {
        var (stream, _) = Open([0x00, 0x03], [0x00, 0xAA], [0xBB], [0x2A, 0x00]);

        var datagram = await stream.ReadCapsuleAsync(Token);
        var unknown = await stream.ReadCapsuleAsync(Token);

        Assert.AreEqual(Http3Capsule.DatagramType, datagram!.Type);
        CollectionAssert.AreEqual(new byte[] { 0x00, 0xAA, 0xBB }, datagram.Value);
        Assert.AreEqual(0x2AUL, unknown!.Type);
        Assert.IsEmpty(unknown.Value);
        Assert.IsNull(await stream.ReadCapsuleAsync(Token));
    }

    [TestMethod]
    public async Task ReadCapsuleAsync_ConnectionEndsPartWayThroughACapsule_ReturnsNull()
    {
        var (stream, _) = Open([0x00, 0x05, 0x00]);

        Assert.IsNull(await stream.ReadCapsuleAsync(Token));
    }

    [TestMethod]
    public async Task ReadCapsuleAsync_CapsuleLongerThanTheLimit_Throws()
    {
        var (stream, _) = Open([0x00, 0x80, 0x10, 0x00, 0x00]);

        await Assert.ThrowsExactlyAsync<InvalidDataException>(() => stream.ReadCapsuleAsync(Token));
    }

    [TestMethod]
    public async Task WriteCapsuleAsync_WritesTypeLengthAndValue()
    {
        var (stream, connection) = Open();

        await stream.WriteCapsuleAsync(new Http3Capsule(0x2A, [1, 2]), Token);

        CollectionAssert.AreEqual(new byte[] { 0x2A, 0x02, 1, 2 }, connection.WrittenBytes);
        await Assert.ThrowsExactlyAsync<ArgumentNullException>(() => stream.WriteCapsuleAsync(null!, Token));
    }

    [TestMethod]
    public async Task SendHttpDatagramAsync_WritesADatagramCapsule()
    {
        var (stream, connection) = Open();

        Assert.IsTrue(await stream.SendHttpDatagramAsync(new byte[] { 0x00, 0x09 }, Token));

        CollectionAssert.AreEqual(new byte[] { 0x00, 0x02, 0x00, 0x09 }, connection.WrittenBytes);
    }

    [TestMethod]
    public async Task ReceiveDatagramAsync_WaitsUntilCancelledThenReturnsNull()
    {
        var (stream, _) = Open();
        using var cancel = new CancellationTokenSource();

        var waiting = stream.ReceiveDatagramAsync(cancel.Token).AsTask();
        await Task.Delay(50, Token);
        Assert.IsFalse(waiting.IsCompleted);
        await cancel.CancelAsync();

        Assert.IsNull(await waiting);
    }
}
