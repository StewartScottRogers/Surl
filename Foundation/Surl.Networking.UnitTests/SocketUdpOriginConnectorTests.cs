using System.Net;
using System.Net.Sockets;
using Surl.Protocol.Abstractions;

namespace Surl.Networking;

/// <summary>
/// <see cref="SocketUdpOriginConnector"/> and its flows (ADR-0216, decision 4; BL-2686) over real loopback
/// UDP sockets on port 0, with a fake resolver and a <see cref="ManualTimeProvider"/> where a rule needs no
/// network. Every socket stays on loopback, so these are fast tests.
/// </summary>
[TestClass]
public sealed class SocketUdpOriginConnectorTests
{
    private static readonly TimeSpan Timeout = TimeSpan.FromSeconds(30);

    public TestContext TestContext { get; set; } = null!;

    [TestMethod]
    public async Task ConnectAsync_LoopbackEcho_SendsADatagramAndReceivesTheEcho()
    {
        using var echo = BindLoopbackSocket();
        var echoed = EchoOnceAsync(echo);
        var connector = new SocketUdpOriginConnector(AllowedOriginRule.LoopbackOnly);

        await using var flow = await connector.ConnectAsync("127.0.0.1", PortOf(echo), Timeout, TestContext.CancellationToken);
        await flow.SendAsync(new byte[] { 1, 2, 3, 4 }, TestContext.CancellationToken);
        var buffer = new byte[16];
        var length = await flow.ReceiveAsync(buffer, TestContext.CancellationToken);

        CollectionAssert.AreEqual(new byte[] { 1, 2, 3, 4 }, buffer[..length]);
        CollectionAssert.AreEqual(new byte[] { 1, 2, 3, 4 }, await echoed);
    }

    [TestMethod]
    public async Task ReceiveAsync_DatagramLongerThanTheBuffer_IsCutToTheBuffer()
    {
        using var echo = BindLoopbackSocket();
        var echoed = EchoOnceAsync(echo);
        var connector = new SocketUdpOriginConnector(AllowedOriginRule.LoopbackOnly);

        await using var flow = await connector.ConnectAsync("127.0.0.1", PortOf(echo), Timeout, TestContext.CancellationToken);
        await flow.SendAsync(new byte[] { 9, 8, 7, 6, 5, 4 }, TestContext.CancellationToken);
        var buffer = new byte[4];
        var length = await flow.ReceiveAsync(buffer, TestContext.CancellationToken);

        Assert.AreEqual(4, length);
        CollectionAssert.AreEqual(new byte[] { 9, 8, 7, 6 }, buffer);
        await echoed;
    }

    [TestMethod]
    public async Task ReceiveAsync_EmptyDatagram_ReturnsZero()
    {
        using var echo = BindLoopbackSocket();
        var echoed = EchoOnceAsync(echo);
        var connector = new SocketUdpOriginConnector(AllowedOriginRule.LoopbackOnly);

        await using var flow = await connector.ConnectAsync("127.0.0.1", PortOf(echo), Timeout, TestContext.CancellationToken);
        await flow.SendAsync(ReadOnlyMemory<byte>.Empty, TestContext.CancellationToken);

        Assert.AreEqual(0, await flow.ReceiveAsync(new byte[8], TestContext.CancellationToken));
        await echoed;
    }

    [TestMethod]
    public async Task ReceiveAsync_AfterAnIcmpError_SkipsItAndDeliversTheNextDatagram()
    {
        // The origin's socket closes, so the flow's send draws an ICMP port-unreachable that a pending
        // receive reports (a reset on Windows, a refusal elsewhere); the origin comes back on the same port.
        var origin = BindLoopbackSocket();
        var port = PortOf(origin);
        var connector = new SocketUdpOriginConnector(AllowedOriginRule.LoopbackOnly);
        await using var flow = await connector.ConnectAsync("127.0.0.1", port, Timeout, TestContext.CancellationToken);
        var flowEnd = (IPEndPoint)FlowLocalEndPoint(flow);
        origin.Dispose();

        var buffer = new byte[16];
        var receive = flow.ReceiveAsync(buffer, TestContext.CancellationToken).AsTask();
        await flow.SendAsync(new byte[] { 1 }, TestContext.CancellationToken);
        using var returned = new Socket(AddressFamily.InterNetwork, SocketType.Dgram, ProtocolType.Udp);
        returned.Bind(new IPEndPoint(IPAddress.Loopback, port));
        await Task.Delay(200, TestContext.CancellationToken);
        await returned.SendToAsync(new byte[] { 7, 7 }, SocketFlags.None, flowEnd, TestContext.CancellationToken);

        var length = await receive;

        CollectionAssert.AreEqual(new byte[] { 7, 7 }, buffer[..length]);
    }

    [TestMethod]
    public async Task ReceiveAsync_FlowDisposedWhileWaiting_ReturnsMinusOne()
    {
        using var echo = BindLoopbackSocket();
        var connector = new SocketUdpOriginConnector(AllowedOriginRule.LoopbackOnly);
        var flow = await connector.ConnectAsync("127.0.0.1", PortOf(echo), Timeout, TestContext.CancellationToken);

        var receive = flow.ReceiveAsync(new byte[8], TestContext.CancellationToken).AsTask();
        await Task.Delay(100, TestContext.CancellationToken);
        await flow.DisposeAsync();

        Assert.AreEqual(-1, await receive);
    }

    [TestMethod]
    public async Task ReceiveAsync_FlowAlreadyDisposed_ReturnsMinusOne()
    {
        using var echo = BindLoopbackSocket();
        var connector = new SocketUdpOriginConnector(AllowedOriginRule.LoopbackOnly);
        var flow = await connector.ConnectAsync("127.0.0.1", PortOf(echo), Timeout, TestContext.CancellationToken);

        await flow.DisposeAsync();
        await flow.DisposeAsync();

        Assert.AreEqual(-1, await flow.ReceiveAsync(new byte[8], TestContext.CancellationToken));
    }

    [TestMethod]
    public async Task ReceiveAsync_Cancelled_ThrowsOperationCanceled()
    {
        using var echo = BindLoopbackSocket();
        var connector = new SocketUdpOriginConnector(AllowedOriginRule.LoopbackOnly);
        await using var flow = await connector.ConnectAsync("127.0.0.1", PortOf(echo), Timeout, TestContext.CancellationToken);
        using var cancellation = CancellationTokenSource.CreateLinkedTokenSource(TestContext.CancellationToken);

        var receive = flow.ReceiveAsync(new byte[8], cancellation.Token).AsTask();
        await cancellation.CancelAsync();

        await Assert.ThrowsAsync<OperationCanceledException>(() => receive);
    }

    [TestMethod]
    public async Task SendAsync_AfterDisposal_ThrowsObjectDisposed()
    {
        using var echo = BindLoopbackSocket();
        var connector = new SocketUdpOriginConnector(AllowedOriginRule.LoopbackOnly);
        var flow = await connector.ConnectAsync("127.0.0.1", PortOf(echo), Timeout, TestContext.CancellationToken);
        await flow.DisposeAsync();

        await Assert.ThrowsExactlyAsync<ObjectDisposedException>(
            () => flow.SendAsync(new byte[] { 1 }, TestContext.CancellationToken).AsTask());
    }

    [TestMethod]
    public async Task SendAsync_DatagramLongerThanTheMaximum_Throws()
    {
        using var echo = BindLoopbackSocket();
        var connector = new SocketUdpOriginConnector(AllowedOriginRule.LoopbackOnly);
        await using var flow = await connector.ConnectAsync("127.0.0.1", PortOf(echo), Timeout, TestContext.CancellationToken);

        await Assert.ThrowsExactlyAsync<ArgumentOutOfRangeException>(
            () => flow.SendAsync(new byte[InMemoryUdpOriginFlow.MaximumDatagramLength + 1], TestContext.CancellationToken).AsTask());
    }

    [TestMethod]
    public async Task ConnectAsync_AddressTheRuleRefuses_IsNotAllowedAndOpensNothing()
    {
        var opened = new List<IPEndPoint>();
        var connector = new SocketUdpOriginConnector(
            AllowedOriginRule.LoopbackOnly, new ManualTimeProvider(), Resolves("93.184.216.34"), target => Opening(opened, target));

        var exception = await Assert.ThrowsExactlyAsync<OriginConnectionException>(
            () => connector.ConnectAsync("example.test", 53, Timeout, TestContext.CancellationToken).AsTask());

        Assert.AreEqual(OriginConnectionFailure.NotAllowed, exception.Failure);
        Assert.IsEmpty(opened);
    }

    [TestMethod]
    public async Task ConnectAsync_TheInstancesOwnEndPoint_IsNotAllowed()
    {
        using var own = BindLoopbackSocket();
        var rule = AllowedOriginRule.LoopbackOnly.WithProxyEndPoint(new IPEndPoint(IPAddress.Loopback, PortOf(own)));
        var connector = new SocketUdpOriginConnector(rule);

        var exception = await Assert.ThrowsExactlyAsync<OriginConnectionException>(
            () => connector.ConnectAsync("127.0.0.1", PortOf(own), Timeout, TestContext.CancellationToken).AsTask());

        Assert.AreEqual(OriginConnectionFailure.NotAllowed, exception.Failure);
    }

    [TestMethod]
    public async Task ConnectAsync_NameThatCannotResolve_IsHostNotFound()
    {
        var connector = new SocketUdpOriginConnector(AllowedOriginRule.LoopbackOnly);

        var exception = await Assert.ThrowsExactlyAsync<OriginConnectionException>(
            () => connector.ConnectAsync("surl-udp-origin.invalid", 53, Timeout, TestContext.CancellationToken).AsTask());

        Assert.AreEqual(OriginConnectionFailure.HostNotFound, exception.Failure);
    }

    [TestMethod]
    public async Task ConnectAsync_NameWithNoAddresses_IsHostNotFound()
    {
        var connector = new SocketUdpOriginConnector(
            AllowedOriginRule.LoopbackOnly, new ManualTimeProvider(), Resolves(), target => throw new InvalidOperationException(target.ToString()));

        var exception = await Assert.ThrowsExactlyAsync<OriginConnectionException>(
            () => connector.ConnectAsync("empty.test", 53, Timeout, TestContext.CancellationToken).AsTask());

        Assert.AreEqual(OriginConnectionFailure.HostNotFound, exception.Failure);
    }

    [TestMethod]
    public async Task ConnectAsync_FirstAddressCannotBeConnected_TriesTheNext()
    {
        var opened = new List<IPEndPoint>();
        var connector = new SocketUdpOriginConnector(
            AllowedOriginRule.LoopbackOnly,
            new ManualTimeProvider(),
            Resolves("::1", "127.0.0.1"),
            target => target.AddressFamily == AddressFamily.InterNetworkV6
                ? throw new SocketException((int)SocketError.NetworkUnreachable)
                : Opening(opened, target));

        await using var flow = await connector.ConnectAsync("localhost", 5300, Timeout, TestContext.CancellationToken);

        CollectionAssert.AreEqual(new[] { new IPEndPoint(IPAddress.Loopback, 5300) }, opened);
    }

    [TestMethod]
    public async Task ConnectAsync_NoAddressCanBeConnected_IsUnreachable()
    {
        var connector = new SocketUdpOriginConnector(
            AllowedOriginRule.LoopbackOnly,
            new ManualTimeProvider(),
            Resolves("127.0.0.1"),
            _ => throw new SocketException((int)SocketError.NetworkUnreachable));

        var exception = await Assert.ThrowsExactlyAsync<OriginConnectionException>(
            () => connector.ConnectAsync("localhost", 5300, Timeout, TestContext.CancellationToken).AsTask());

        Assert.AreEqual(OriginConnectionFailure.Unreachable, exception.Failure);
        Assert.IsInstanceOfType<SocketException>(exception.InnerException);
    }

    [TestMethod]
    public void OpenConnectedSocket_LinkLocalAddressOnAnInterfaceThatDoesNotExist_ThrowsSocketException()
    {
        var noSuchInterface = new IPEndPoint(IPAddress.Parse("fe80::1%65000"), 5300);

        Assert.ThrowsExactly<SocketException>(() => SocketUdpOriginConnector.OpenConnectedSocket(noSuchInterface));
    }

    [TestMethod]
    public async Task ConnectAsync_NameDoesNotResolveInTime_IsTimedOut()
    {
        var time = new ManualTimeProvider();
        var connector = new SocketUdpOriginConnector(
            AllowedOriginRule.LoopbackOnly,
            time,
            async (_, cancellationToken) =>
            {
                await Task.Delay(System.Threading.Timeout.Infinite, cancellationToken);
                throw new InvalidOperationException("Unreachable.");
            },
            target => throw new InvalidOperationException(target.ToString()));

        var connect = connector.ConnectAsync("slow.test", 53, Timeout, TestContext.CancellationToken).AsTask();
        await time.FirstTimerCreated;
        time.Advance(Timeout);

        var exception = await Assert.ThrowsExactlyAsync<OriginConnectionException>(() => connect);
        Assert.AreEqual(OriginConnectionFailure.TimedOut, exception.Failure);
        StringAssert.Contains(exception.Message, "slow.test:53");
    }

    [TestMethod]
    public async Task ConnectAsync_CallerCancels_ThrowsOperationCanceled()
    {
        using var cancellation = CancellationTokenSource.CreateLinkedTokenSource(TestContext.CancellationToken);
        var connector = new SocketUdpOriginConnector(
            AllowedOriginRule.LoopbackOnly,
            new ManualTimeProvider(),
            async (_, cancellationToken) =>
            {
                await cancellation.CancelAsync();
                cancellationToken.ThrowIfCancellationRequested();
                return [];
            },
            target => throw new InvalidOperationException(target.ToString()));

        await Assert.ThrowsAsync<OperationCanceledException>(
            () => connector.ConnectAsync("localhost", 53, Timeout, cancellation.Token).AsTask());
    }

    [TestMethod]
    [DataRow(0)]
    [DataRow(65536)]
    public async Task ConnectAsync_PortOutOfRange_Throws(int port)
    {
        var connector = new SocketUdpOriginConnector(AllowedOriginRule.LoopbackOnly);

        await Assert.ThrowsExactlyAsync<ArgumentOutOfRangeException>(
            () => connector.ConnectAsync("127.0.0.1", port, Timeout, TestContext.CancellationToken).AsTask());
    }

    [TestMethod]
    public async Task ConnectAsync_EmptyHost_Throws()
    {
        var connector = new SocketUdpOriginConnector(AllowedOriginRule.LoopbackOnly);

        await Assert.ThrowsExactlyAsync<ArgumentException>(
            () => connector.ConnectAsync(string.Empty, 53, Timeout, TestContext.CancellationToken).AsTask());
    }

    [TestMethod]
    public void Constructor_NullRule_Throws()
    {
        Assert.ThrowsExactly<ArgumentNullException>(() => new SocketUdpOriginConnector(null!));
    }

    private static Func<string, CancellationToken, Task<IPAddress[]>> Resolves(params string[] addresses) =>
        (_, _) => Task.FromResult(addresses.Select(IPAddress.Parse).ToArray());

    private static Socket Opening(List<IPEndPoint> opened, IPEndPoint target)
    {
        opened.Add(target);

        return new Socket(target.AddressFamily, SocketType.Dgram, ProtocolType.Udp);
    }

    private static Socket BindLoopbackSocket()
    {
        var socket = new Socket(AddressFamily.InterNetwork, SocketType.Dgram, ProtocolType.Udp);
        socket.Bind(new IPEndPoint(IPAddress.Loopback, 0));

        return socket;
    }

    private static int PortOf(Socket socket) => ((IPEndPoint)socket.LocalEndPoint!).Port;

    private static EndPoint FlowLocalEndPoint(IUdpOriginFlow flow) =>
        ((SocketUdpOriginFlow)flow).LocalEndPoint;

    private async Task<byte[]> EchoOnceAsync(Socket echo)
    {
        var buffer = new byte[65536];
        var received = await echo.ReceiveFromAsync(buffer, SocketFlags.None, new IPEndPoint(IPAddress.Any, 0), TestContext.CancellationToken);
        var datagram = buffer[..received.ReceivedBytes];
        await echo.SendToAsync(datagram, SocketFlags.None, received.RemoteEndPoint, TestContext.CancellationToken);

        return datagram;
    }
}
