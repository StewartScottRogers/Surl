namespace Surl.Networking;

[TestClass]
public sealed class ReadAheadPrefixStreamTests
{
    public TestContext TestContext { get; set; } = null!;

    [TestMethod]
    public async Task ReadAsync_Memory_ReturnsThePeekedByteThenTheTransportsBytes()
    {
        var stream = new ReadAheadPrefixStream([0x16], null, new MemoryStream([0x03, 0x01]));
        var buffer = new byte[8];

        var first = await stream.ReadAsync(buffer.AsMemory(), TestContext.CancellationToken);
        var firstByte = buffer[0];
        var second = await stream.ReadAsync(buffer.AsMemory(), TestContext.CancellationToken);

        Assert.AreEqual(1, first);
        Assert.AreEqual((byte)0x16, firstByte);
        Assert.AreEqual(2, second);
        Assert.AreEqual((byte)0x03, buffer[0]);
    }

    [TestMethod]
    public async Task ReadAsync_EmptyBuffer_KeepsThePeekedByte()
    {
        var stream = new ReadAheadPrefixStream([0x16], null, new MemoryStream([0x03]));
        var buffer = new byte[1];

        var empty = await stream.ReadAsync(Memory<byte>.Empty, TestContext.CancellationToken);
        var first = await stream.ReadAsync(buffer.AsMemory(), TestContext.CancellationToken);

        Assert.AreEqual(0, empty);
        Assert.AreEqual(1, first);
        Assert.AreEqual((byte)0x16, buffer[0]);
    }

    [TestMethod]
    public async Task ReadAsync_Array_ReturnsThePeekedByteFirst()
    {
        var stream = new ReadAheadPrefixStream([0x16], null, new MemoryStream([0x03]));
        var buffer = new byte[4];

        var count = await stream.ReadAsync(buffer, 1, 3, TestContext.CancellationToken);

        Assert.AreEqual(1, count);
        Assert.AreEqual((byte)0x16, buffer[1]);
    }

    [TestMethod]
    public void Read_Array_ReturnsThePeekedByteThenTheTransportsBytes()
    {
        var stream = new ReadAheadPrefixStream([0x16], null, new MemoryStream([0x03, 0x01]));
        var buffer = new byte[8];

        var first = stream.Read(buffer, 0, 8);
        var firstByte = buffer[0];
        var second = stream.Read(buffer, 2, 6);

        Assert.AreEqual(1, first);
        Assert.AreEqual((byte)0x16, firstByte);
        Assert.AreEqual(2, second);
        Assert.AreEqual((byte)0x01, buffer[3]);
    }

    [TestMethod]
    public void Read_NullBuffer_Throws()
    {
        var stream = new ReadAheadPrefixStream([0x16], null, new MemoryStream());

        Assert.ThrowsExactly<ArgumentNullException>(() => stream.Read(null!, 0, 1));
    }

    [TestMethod]
    public async Task Write_EveryOverload_WritesToTheTransport()
    {
        var transport = new MemoryStream();
        var stream = new ReadAheadPrefixStream([0x16], null, transport);

        stream.Write([0x01], 0, 1);
        await stream.WriteAsync(new byte[] { 0x02 }.AsMemory(), TestContext.CancellationToken);
        await stream.WriteAsync([0x00, 0x03], 1, 1, TestContext.CancellationToken);
        stream.Flush();
        await stream.FlushAsync(TestContext.CancellationToken);

        CollectionAssert.AreEqual(new byte[] { 0x01, 0x02, 0x03 }, transport.ToArray());
    }

    [TestMethod]
    public void Capabilities_ReadAndWriteButNoSeek()
    {
        var stream = new ReadAheadPrefixStream([0x16], null, new MemoryStream());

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
    public void Dispose_LeavesTheTransportOpen()
    {
        var transport = new MemoryStream();
        var stream = new ReadAheadPrefixStream([0x16], null, transport);

        stream.Dispose();

        Assert.IsTrue(transport.CanRead);
    }

    [TestMethod]
    public async Task ReadAsync_SeveralReadAheadBytesAndASmallBuffer_ReturnsThemInOrderBeforeTheTransport()
    {
        var stream = new ReadAheadPrefixStream([1, 2, 3], null, new MemoryStream([4]));
        var buffer = new byte[2];

        var first = await stream.ReadAsync(buffer.AsMemory(), TestContext.CancellationToken);
        var firstBytes = buffer.ToArray();
        var second = await stream.ReadAsync(buffer.AsMemory(), TestContext.CancellationToken);
        var secondByte = buffer[0];
        var third = await stream.ReadAsync(buffer.AsMemory(), TestContext.CancellationToken);

        Assert.AreEqual(2, first);
        CollectionAssert.AreEqual(new byte[] { 1, 2 }, firstBytes);
        Assert.AreEqual(1, second);
        Assert.AreEqual((byte)3, secondByte);
        Assert.AreEqual(1, third);
        Assert.AreEqual((byte)4, buffer[0]);
    }

    [TestMethod]
    public async Task ReadAsync_EmptyBufferWithReadAheadBytesLeft_ReturnsZeroWithoutReadingTheTransport()
    {
        var stream = new ReadAheadPrefixStream([0x16], null, new NeverReadyStream());
        var buffer = new byte[1];

        var empty = await stream.ReadAsync(Memory<byte>.Empty, TestContext.CancellationToken);
        var first = await stream.ReadAsync(buffer.AsMemory(), TestContext.CancellationToken);

        Assert.AreEqual(0, empty);
        Assert.AreEqual(1, first);
        Assert.AreEqual((byte)0x16, buffer[0]);
    }

    [TestMethod]
    public async Task ReadAsync_UntakenRead_ServesItsBytesAfterTheReadAheadAndBeforeTheTransport()
    {
        var untakenRead = Task.FromResult<ReadOnlyMemory<byte>>(new byte[] { 3, 4, 5 });
        var stream = new ReadAheadPrefixStream([1, 2], untakenRead, new MemoryStream([6]));
        var buffer = new byte[2];
        var served = new List<byte>();

        int count;
        while ((count = await stream.ReadAsync(buffer.AsMemory(), TestContext.CancellationToken)) > 0)
        {
            served.AddRange(buffer.AsSpan(0, count));
        }

        CollectionAssert.AreEqual(new byte[] { 1, 2, 3, 4, 5, 6 }, served);
    }

    [TestMethod]
    public async Task ReadAsync_EmptyBufferWhileTheReadWaits_WaitsForItAndKeepsItsBytes()
    {
        var untakenRead = new TaskCompletionSource<ReadOnlyMemory<byte>>();
        var stream = new ReadAheadPrefixStream([], untakenRead.Task, new NeverReadyStream());
        var buffer = new byte[4];

        var empty = stream.ReadAsync(Memory<byte>.Empty, TestContext.CancellationToken).AsTask();
        var waited = !empty.IsCompleted;
        untakenRead.SetResult(new byte[] { 7 });
        var emptyCount = await Bounded(empty);
        var count = await Bounded(stream.ReadAsync(buffer.AsMemory(), TestContext.CancellationToken).AsTask());

        Assert.IsTrue(waited);
        Assert.AreEqual(0, emptyCount);
        Assert.AreEqual(1, count);
        Assert.AreEqual((byte)7, buffer[0]);
    }

    [TestMethod]
    public async Task ReadAsync_UntakenReadEndedWithNothing_ReturnsZero()
    {
        var stream = new ReadAheadPrefixStream([1], Task.FromResult(ReadOnlyMemory<byte>.Empty), new NeverReadyStream());
        var buffer = new byte[4];

        var first = await stream.ReadAsync(buffer.AsMemory(), TestContext.CancellationToken);
        var second = await stream.ReadAsync(buffer.AsMemory(), TestContext.CancellationToken);
        var third = await stream.ReadAsync(buffer.AsMemory(), TestContext.CancellationToken);

        Assert.AreEqual(1, first);
        Assert.AreEqual(0, second);
        Assert.AreEqual(0, third);
    }

    [TestMethod]
    public async Task ReadAsync_CancelledWhileTheReadWaits_ThrowsAndTheNextReadGetsItsBytes()
    {
        var untakenRead = new TaskCompletionSource<ReadOnlyMemory<byte>>();
        var stream = new ReadAheadPrefixStream([], untakenRead.Task, new NeverReadyStream());
        using var cancellation = CancellationTokenSource.CreateLinkedTokenSource(TestContext.CancellationToken);
        var buffer = new byte[4];

        var cancelled = stream.ReadAsync(buffer.AsMemory(), cancellation.Token).AsTask();
        await cancellation.CancelAsync();
        await Assert.ThrowsAsync<OperationCanceledException>(() => Bounded(cancelled));
        untakenRead.SetResult(new byte[] { 8, 9 });
        var count = await Bounded(stream.ReadAsync(buffer.AsMemory(), TestContext.CancellationToken).AsTask());

        Assert.AreEqual(2, count);
        CollectionAssert.AreEqual(new byte[] { 8, 9 }, buffer[..count]);
    }

    [TestMethod]
    public async Task ReadAsync_UntakenReadFaulted_ThrowsEveryTime()
    {
        var reset = new IOException("The peer reset the connection.");
        var stream = new ReadAheadPrefixStream([], Task.FromException<ReadOnlyMemory<byte>>(reset), new NeverReadyStream());
        var buffer = new byte[4];

        var first = await Assert.ThrowsExactlyAsync<IOException>(
            () => stream.ReadAsync(buffer.AsMemory(), TestContext.CancellationToken).AsTask());
        var second = await Assert.ThrowsExactlyAsync<IOException>(
            () => stream.ReadAsync(buffer.AsMemory(), TestContext.CancellationToken).AsTask());

        Assert.AreSame(reset, first);
        Assert.AreSame(reset, second);
    }

    [TestMethod]
    public void Read_WhileAReadIsUntaken_ThrowsNotSupportedException()
    {
        var untakenRead = new TaskCompletionSource<ReadOnlyMemory<byte>>();
        var stream = new ReadAheadPrefixStream([0x16], untakenRead.Task, new NeverReadyStream());
        var buffer = new byte[4];

        var first = stream.Read(buffer, 0, 4);

        Assert.AreEqual(1, first);
        Assert.AreEqual((byte)0x16, buffer[0]);
        Assert.ThrowsExactly<NotSupportedException>(() => stream.Read(buffer, 0, 4));
    }

    private Task<int> Bounded(Task<int> read) => read.WaitAsync(SecuredConnectionAssert.HangGuard, TestContext.CancellationToken);
}
