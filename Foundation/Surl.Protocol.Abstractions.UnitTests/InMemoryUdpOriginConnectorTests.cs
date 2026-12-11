namespace Surl.Protocol.Abstractions;

/// <summary>
/// <see cref="InMemoryUdpOriginConnector"/> and <see cref="InMemoryUdpOriginFlow"/>, the outbound
/// UDP seam's test double (ADR-0216, decision 4).
/// </summary>
[TestClass]
public sealed class InMemoryUdpOriginConnectorTests
{
    private static readonly TimeSpan Timeout = TimeSpan.FromSeconds(30);

    public TestContext TestContext { get; set; } = null!;

    [TestMethod]
    public async Task ConnectAsync_UnrefusedDestination_HandsOutAFlowAndRecordsTheRequest()
    {
        var connector = new InMemoryUdpOriginConnector();

        var flow = await connector.ConnectAsync("dns.example", 53, Timeout, TestContext.CancellationToken);

        Assert.AreSame(flow, connector.Flows.Single());
        Assert.AreEqual("dns.example", connector.Flows[0].Host);
        Assert.AreEqual(53, connector.Flows[0].Port);
        CollectionAssert.AreEqual(new[] { new OriginConnectionRequest("dns.example", 53, Timeout) }, connector.Requests.ToArray());
    }

    [TestMethod]
    public async Task ConnectAsync_RefusedDestination_ThrowsTheChosenFailureAndRecordsTheRequest()
    {
        var connector = new InMemoryUdpOriginConnector().Refuse("Blocked.Example", 53, OriginConnectionFailure.NotAllowed);

        var exception = await Assert.ThrowsExactlyAsync<OriginConnectionException>(
            async () => await connector.ConnectAsync("blocked.example", 53, Timeout, TestContext.CancellationToken));

        Assert.AreEqual(OriginConnectionFailure.NotAllowed, exception.Failure);
        Assert.HasCount(1, connector.Requests);
        Assert.IsEmpty(connector.Flows);
    }

    [TestMethod]
    public async Task ConnectAsync_RefusalForAnotherPort_DoesNotApply()
    {
        var connector = new InMemoryUdpOriginConnector().Refuse("host.example", 53, OriginConnectionFailure.Unreachable);

        var flow = await connector.ConnectAsync("host.example", 54, Timeout, TestContext.CancellationToken);

        Assert.IsNotNull(flow);
    }

    [TestMethod]
    public async Task ConnectAsync_CancelledToken_Throws()
    {
        var connector = new InMemoryUdpOriginConnector();
        using var source = new CancellationTokenSource();
        await source.CancelAsync();

        await Assert.ThrowsExactlyAsync<OperationCanceledException>(
            async () => await connector.ConnectAsync("host.example", 53, Timeout, source.Token));
    }

    [TestMethod]
    public void ConnectAsyncRefuseAndFlow_EmptyHost_Throw()
    {
        var connector = new InMemoryUdpOriginConnector();

        Assert.ThrowsExactly<ArgumentException>(() => connector.Refuse("", 53, OriginConnectionFailure.Unreachable));
        Assert.ThrowsExactly<ArgumentException>(() => connector.ConnectAsync("", 53, Timeout, TestContext.CancellationToken));
        Assert.ThrowsExactly<ArgumentException>(() => new InMemoryUdpOriginFlow("", 53));
    }

    [TestMethod]
    public async Task SendAsync_Datagram_IsRecordedAsACopy()
    {
        var flow = new InMemoryUdpOriginFlow("host.example", 53);
        var datagram = new byte[] { 1, 2, 3 };

        await flow.SendAsync(datagram, TestContext.CancellationToken);
        datagram[0] = 9;

        Assert.HasCount(1, flow.SentDatagrams);
        CollectionAssert.AreEqual(new byte[] { 1, 2, 3 }, flow.SentDatagrams[0]);
    }

    [TestMethod]
    public async Task SendAsync_CancelledTooLongOrDisposed_Throws()
    {
        var flow = new InMemoryUdpOriginFlow("host.example", 53);
        using var source = new CancellationTokenSource();
        await source.CancelAsync();

        await Assert.ThrowsExactlyAsync<OperationCanceledException>(async () => await flow.SendAsync(new byte[1], source.Token));
        await Assert.ThrowsExactlyAsync<ArgumentException>(
            async () => await flow.SendAsync(new byte[InMemoryUdpOriginFlow.MaximumDatagramLength + 1], TestContext.CancellationToken));
        await flow.SendAsync(new byte[InMemoryUdpOriginFlow.MaximumDatagramLength], TestContext.CancellationToken);
        await flow.DisposeAsync();
        await Assert.ThrowsExactlyAsync<ObjectDisposedException>(async () => await flow.SendAsync(new byte[1], TestContext.CancellationToken));
        Assert.IsTrue(flow.Disposed);
    }

    [TestMethod]
    [Timeout(30000, CooperativeCancellation = true)]
    public async Task ReceiveAsync_QueuedDatagrams_AreDeliveredInOrderAndCutToTheBuffer()
    {
        var flow = new InMemoryUdpOriginFlow("host.example", 53);
        Assert.IsTrue(flow.DeliverFromOrigin(new byte[] { 1, 2, 3, 4 }));
        Assert.IsTrue(flow.DeliverFromOrigin(ReadOnlyMemory<byte>.Empty));
        var buffer = new byte[2];

        var first = await flow.ReceiveAsync(buffer, TestContext.CancellationToken);
        var firstBytes = buffer.ToArray();
        var second = await flow.ReceiveAsync(buffer, TestContext.CancellationToken);

        Assert.AreEqual(2, first);
        CollectionAssert.AreEqual(new byte[] { 1, 2 }, firstBytes);
        Assert.AreEqual(0, second);
    }

    [TestMethod]
    [Timeout(30000, CooperativeCancellation = true)]
    public async Task ReceiveAsync_PendingReceive_GetsALaterDelivery()
    {
        var flow = new InMemoryUdpOriginFlow("host.example", 53);
        var buffer = new byte[8];

        var pending = flow.ReceiveAsync(buffer, TestContext.CancellationToken).AsTask();
        flow.DeliverFromOrigin(new byte[] { 7 });

        Assert.AreEqual(1, await pending);
        Assert.AreEqual(7, buffer[0]);
    }

    [TestMethod]
    [Timeout(30000, CooperativeCancellation = true)]
    public async Task ReceiveAsync_Cancelled_EndsAPendingReceive()
    {
        var flow = new InMemoryUdpOriginFlow("host.example", 53);
        using var source = CancellationTokenSource.CreateLinkedTokenSource(TestContext.CancellationToken);

        var pending = flow.ReceiveAsync(new byte[8], source.Token).AsTask();
        await source.CancelAsync();

        await Assert.ThrowsAsync<OperationCanceledException>(async () => await pending);
        await Assert.ThrowsExactlyAsync<OperationCanceledException>(async () => await flow.ReceiveAsync(new byte[8], source.Token));
    }

    [TestMethod]
    [Timeout(30000, CooperativeCancellation = true)]
    public async Task ReceiveAsync_Disposed_EndsAPendingReceiveWithMinusOne()
    {
        var flow = new InMemoryUdpOriginFlow("host.example", 53);

        var pending = flow.ReceiveAsync(new byte[8], TestContext.CancellationToken).AsTask();
        await flow.DisposeAsync();
        await flow.DisposeAsync();

        Assert.AreEqual(-1, await pending);
        Assert.AreEqual(-1, await flow.ReceiveAsync(new byte[8], TestContext.CancellationToken));
        Assert.IsFalse(flow.DeliverFromOrigin(new byte[] { 1 }));
    }

    [TestMethod]
    [Timeout(30000, CooperativeCancellation = true)]
    public async Task DisposeAsync_WithQueuedDatagrams_DiscardsThem()
    {
        var flow = new InMemoryUdpOriginFlow("host.example", 53);
        flow.DeliverFromOrigin(new byte[] { 1 });

        await flow.DisposeAsync();

        Assert.AreEqual(-1, await flow.ReceiveAsync(new byte[8], TestContext.CancellationToken));
    }

    [TestMethod]
    public void DeliverFromOrigin_FullQueueOrTooLong_DropsOrThrows()
    {
        var flow = new InMemoryUdpOriginFlow("host.example", 53);

        for (var queued = 0; queued < InMemoryUdpOriginFlow.MaximumQueuedDatagrams; queued++)
        {
            Assert.IsTrue(flow.DeliverFromOrigin(new byte[1]));
        }

        Assert.IsFalse(flow.DeliverFromOrigin(new byte[1]));
        Assert.ThrowsExactly<ArgumentException>(
            () => flow.DeliverFromOrigin(new byte[InMemoryUdpOriginFlow.MaximumDatagramLength + 1]));
    }
}
