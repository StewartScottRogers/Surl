using System.Net;
using System.Net.Sockets;
using System.Text;
using Surl.Protocol.Abstractions;

namespace Surl.Networking;

/// <summary>
/// <see cref="VmSocketConnectionListener"/> (ADR-0218). The refusals and the accept loop are fast tests on every
/// platform, the accept loop over a loopback TCP socket injected where the raw-family socket would be made; the
/// tests that bind a real Hyper-V socket are Windows-only and are Inconclusive where the machine has no Hyper-V
/// sockets or the service is not registered.
/// </summary>
[TestClass]
public sealed class VmSocketConnectionListenerTests
{
    public TestContext TestContext { get; set; } = null!;

    [TestMethod]
    public async Task ReportDroppedConnectionsTo_AReport_ReachesTheAccepts()
    {
        await using var listener = await StartOverLoopbackAsync(VsockUrl(), TestContext.CancellationToken);
        Action<string> report = static _ => { };

        listener.ReportDroppedConnectionsTo(report);

        Assert.AreSame(report, listener.DroppedConnectionReport);
        Assert.ThrowsExactly<ArgumentNullException>(() => listener.ReportDroppedConnectionsTo(null!));
    }

    private static ListenUrl HyperVUrl(Guid vmId) =>
        new("http", "localhost", 80) { VmSocket = VmSocketAddress.ForHyperV(vmId, Guid.NewGuid()) };

    private static ListenUrl VsockUrl() =>
        new("http", "localhost", 80) { VmSocket = VmSocketAddress.ForVsock(VmSocketAddress.LocalCid, 1) };

    private static Socket NeverCreated(VmSocketAddress address) =>
        throw new InvalidOperationException("No socket should have been made.");

    private static Socket LoopbackListener(VmSocketAddress address)
    {
        var socket = new Socket(AddressFamily.InterNetwork, SocketType.Stream, ProtocolType.Tcp);
        socket.Bind(new IPEndPoint(IPAddress.Loopback, 0));
        socket.Listen();

        return socket;
    }

    private static Task<VmSocketConnectionListener> StartOverLoopbackAsync(ListenUrl listenUrl, CancellationToken token) =>
        VmSocketConnectionListener.StartAsync(listenUrl, null, token, null, true, true, LoopbackListener).AsTask();

    private static async Task<Socket> ConnectAsync(VmSocketConnectionListener listener, CancellationToken token)
    {
        var client = new Socket(AddressFamily.InterNetwork, SocketType.Stream, ProtocolType.Tcp);
        await client.ConnectAsync((IPEndPoint)listener.BoundEndPoints[0], token);

        return client;
    }

    // ---- refusals, every platform ----

    [TestMethod]
    public async Task StartAsync_NoListenUrl_IsRefused()
    {
        await Assert.ThrowsExactlyAsync<ArgumentNullException>(
            async () => await VmSocketConnectionListener.StartAsync(null!, null, TestContext.CancellationToken));
    }

    [TestMethod]
    public async Task StartAsync_ListenUrlWithoutAVmSocket_IsRefused()
    {
        await Assert.ThrowsExactlyAsync<ArgumentException>(
            async () => await VmSocketConnectionListener.StartAsync(new ListenUrl("http", "localhost", 80), null, TestContext.CancellationToken));
    }

    [TestMethod]
    public async Task StartAsync_CancelledToken_IsCancelledBeforeAnySocketIsMade()
    {
        using var cancelled = new CancellationTokenSource();
        await cancelled.CancelAsync();

        await Assert.ThrowsExactlyAsync<OperationCanceledException>(
            async () => await VmSocketConnectionListener.StartAsync(VsockUrl(), null, cancelled.Token, null, true, true, NeverCreated));
    }

    [TestMethod]
    [DataRow(false, true)]
    [DataRow(true, false)]
    public async Task StartAsync_FamilyMissingOnThePlatform_IsVmSocketUnsupportedAndMakesNoSocket(bool isWindows, bool isLinux)
    {
        var listenUrl = isWindows ? VsockUrl() : HyperVUrl(Guid.NewGuid());

        var exception = await Assert.ThrowsExactlyAsync<ListenerBindException>(
            async () => await VmSocketConnectionListener.StartAsync(listenUrl, null, TestContext.CancellationToken, null, isWindows, isLinux, NeverCreated));

        Assert.AreEqual(ListenerBindFailure.VmSocketUnsupported, exception.Failure);
    }

    [TestMethod]
    [DataRow(SocketError.AddressFamilyNotSupported, ListenerBindFailure.VmSocketFamilyUnavailable)]
    [DataRow(SocketError.AddressAlreadyInUse, ListenerBindFailure.AddressInUse)]
    [DataRow(SocketError.AccessDenied, ListenerBindFailure.VmSocketServiceNotRegistered)]
    public async Task StartAsync_TheSystemRefusesTheSocket_IsClassified(SocketError error, ListenerBindFailure expected)
    {
        Socket Refuse(VmSocketAddress address) => throw new SocketException((int)error);

        var exception = await Assert.ThrowsExactlyAsync<ListenerBindException>(
            async () => await VmSocketConnectionListener.StartAsync(
                HyperVUrl(Guid.NewGuid()), null, TestContext.CancellationToken, null, true, false, Refuse));

        Assert.AreEqual(expected, exception.Failure);
        Assert.IsInstanceOfType<SocketException>(exception.InnerException);
    }

    [TestMethod]
    [OSCondition(ConditionMode.Exclude, OperatingSystems.Windows)]
    public async Task StartAsync_HyperVOffWindows_IsVmSocketUnsupported()
    {
        var exception = await Assert.ThrowsExactlyAsync<ListenerBindException>(
            async () => await new SocketListenerFactory(null).StartConnectionListenerAsync(HyperVUrl(Guid.NewGuid()), TestContext.CancellationToken));

        Assert.AreEqual(ListenerBindFailure.VmSocketUnsupported, exception.Failure);
    }

    // ---- accepting, over an injected socket ----

    [TestMethod]
    public async Task AcceptAsync_HandsOverTheConnectionAndExchangesBytesBothWays()
    {
        await using var listener = await StartOverLoopbackAsync(HyperVUrl(VmSocketAddress.ChildrenVmId), TestContext.CancellationToken);
        using var client = await ConnectAsync(listener, TestContext.CancellationToken);

        await using var connection = await listener.AcceptAsync(TestContext.CancellationToken);
        await client.SendAsync(Encoding.ASCII.GetBytes("ping"), TestContext.CancellationToken);
        var received = new byte[4];
        var count = await connection.ReadAsync(received, TestContext.CancellationToken);
        await connection.WriteAsync(Encoding.ASCII.GetBytes("pong"), TestContext.CancellationToken);
        var reply = new byte[4];
        var replyCount = await client.ReceiveAsync(reply, TestContext.CancellationToken);

        Assert.AreEqual("ping", Encoding.ASCII.GetString(received, 0, count));
        Assert.AreEqual("pong", Encoding.ASCII.GetString(reply, 0, replyCount));
        Assert.AreSame(listener.BoundEndPoints[0], connection.LocalEndPoint);
        Assert.IsInstanceOfType<IPEndPoint>(connection.RemoteEndPoint);
    }

    [TestMethod]
    public async Task AcceptAsync_ConnectionsInTurn_AreEachHandedOver()
    {
        await using var listener = await StartOverLoopbackAsync(VsockUrl(), TestContext.CancellationToken);
        using var first = await ConnectAsync(listener, TestContext.CancellationToken);
        using var second = await ConnectAsync(listener, TestContext.CancellationToken);

        await using var firstConnection = await listener.AcceptAsync(TestContext.CancellationToken);
        await using var secondConnection = await listener.AcceptAsync(TestContext.CancellationToken);

        Assert.AreNotSame(firstConnection, secondConnection);
    }

    [TestMethod]
    public async Task AcceptAsync_EndpointNamesOneVmAndThePeerIsNotThatVm_ClosesItUnansweredAndKeepsWaiting()
    {
        await using var listener = await StartOverLoopbackAsync(HyperVUrl(Guid.NewGuid()), TestContext.CancellationToken);
        using var stranger = await ConnectAsync(listener, TestContext.CancellationToken);
        using var stopAfter = CancellationTokenSource.CreateLinkedTokenSource(TestContext.CancellationToken);
        stopAfter.CancelAfter(TimeSpan.FromSeconds(2));

        await Assert.ThrowsAsync<OperationCanceledException>(async () => await listener.AcceptAsync(stopAfter.Token));
        var received = await stranger.ReceiveAsync(new byte[1], TestContext.CancellationToken);

        Assert.AreEqual(0, received);
    }

    // Accepts one connection over the loopback socket with the peer the test says, and returns what the listener
    // reported as refused and what the client saw of the close.
    private async Task<(List<(EndPoint? Peer, string Reason)> Refused, int ClientReceived)> RefuseOneAsync(ListenUrl listenUrl, EndPoint? peer)
    {
        await using var listener = await StartOverLoopbackAsync(listenUrl, TestContext.CancellationToken);
        var refused = new List<(EndPoint? Peer, string Reason)>();
        listener.ReportRefusedPeersTo((refusedPeer, reason) => refused.Add((refusedPeer, reason)));
        listener.ReadPeersWith(_ => peer);
        using var client = await ConnectAsync(listener, TestContext.CancellationToken);
        using var stopAfter = CancellationTokenSource.CreateLinkedTokenSource(TestContext.CancellationToken);
        stopAfter.CancelAfter(TimeSpan.FromSeconds(2));

        await Assert.ThrowsAsync<OperationCanceledException>(async () => await listener.AcceptAsync(stopAfter.Token));
        var received = await client.ReceiveAsync(new byte[1], TestContext.CancellationToken);

        return (refused, received);
    }

    [TestMethod]
    public async Task AcceptAsync_PeerIsAnotherVm_ReportsOneRefusalNamingThePeerAndClosesItUnanswered()
    {
        var stranger = VmSocketPeer.ForHyperV(Guid.NewGuid(), Guid.NewGuid());

        var (refused, received) = await RefuseOneAsync(HyperVUrl(Guid.NewGuid()), stranger);

        Assert.HasCount(1, refused);
        Assert.AreSame(stranger, refused[0].Peer);
        Assert.AreEqual(PeerRefusedEvent.WrongVirtualMachine, refused[0].Reason);
        Assert.AreEqual(0, received);
    }

    [TestMethod]
    public async Task AcceptAsync_PeerCannotBeRead_ReportsOneRefusalWithNoPeerAndClosesItUnanswered()
    {
        var (refused, received) = await RefuseOneAsync(HyperVUrl(Guid.NewGuid()), null);

        Assert.HasCount(1, refused);
        Assert.IsNull(refused[0].Peer);
        Assert.AreEqual(PeerRefusedEvent.PeerUnreadable, refused[0].Reason);
        Assert.AreEqual(0, received);
    }

    [TestMethod]
    public async Task AcceptAsync_EndpointAcceptsEveryPartition_ReportsNoRefusalForAnyVm()
    {
        await using var listener = await StartOverLoopbackAsync(HyperVUrl(VmSocketAddress.ChildrenVmId), TestContext.CancellationToken);
        var refused = new List<EndPoint?>();
        listener.ReportRefusedPeersTo((peer, _) => refused.Add(peer));
        listener.ReadPeersWith(_ => VmSocketPeer.ForHyperV(Guid.NewGuid(), Guid.NewGuid()));
        using var client = await ConnectAsync(listener, TestContext.CancellationToken);

        await using var connection = await listener.AcceptAsync(TestContext.CancellationToken);

        Assert.IsEmpty(refused);
        Assert.IsInstanceOfType<VmSocketPeer>(connection.RemoteEndPoint);
    }

    [TestMethod]
    public async Task ReportRefusedPeersTo_NoReport_IsRefused()
    {
        await using var listener = await StartOverLoopbackAsync(VsockUrl(), TestContext.CancellationToken);

        Assert.Throws<ArgumentNullException>(() => listener.ReportRefusedPeersTo(null!));
    }

    [TestMethod]
    public async Task AcceptAsync_PeerIsRefusedAndNobodyAskedForReports_StillClosesIt()
    {
        await using var listener = await StartOverLoopbackAsync(HyperVUrl(Guid.NewGuid()), TestContext.CancellationToken);
        listener.ReadPeersWith(_ => null);
        using var client = await ConnectAsync(listener, TestContext.CancellationToken);
        using var stopAfter = CancellationTokenSource.CreateLinkedTokenSource(TestContext.CancellationToken);
        stopAfter.CancelAfter(TimeSpan.FromSeconds(2));

        await Assert.ThrowsAsync<OperationCanceledException>(async () => await listener.AcceptAsync(stopAfter.Token));

        Assert.AreEqual(0, await client.ReceiveAsync(new byte[1], TestContext.CancellationToken));
    }

    [TestMethod]
    public async Task AcceptAsync_AfterDispose_IsObjectDisposed()
    {
        var listener = await StartOverLoopbackAsync(VsockUrl(), TestContext.CancellationToken);
        await listener.DisposeAsync();
        await listener.DisposeAsync();

        await Assert.ThrowsExactlyAsync<ObjectDisposedException>(async () => await listener.AcceptAsync(TestContext.CancellationToken));
    }

    [TestMethod]
    public async Task BoundEndPoints_AVmEndPoint_IsDescribedAsAPeer()
    {
        var endPoint = new VmSocketEndPoint(VmSocketAddress.ForVsock(2, 9), 40);

        Assert.AreEqual("vsock:2:9", VmSocketConnectionListener.Describe(endPoint)!.ToString());
        Assert.IsInstanceOfType<VmSocketPeer>(VmSocketConnectionListener.Describe(endPoint));
        Assert.IsNull(VmSocketConnectionListener.Describe(null));
        await Task.CompletedTask;
    }

    [TestMethod]
    [OSCondition(ConditionMode.Exclude, OperatingSystems.Linux)]
    public async Task StartConnectionListenerAsync_VsockListenUrlOffLinux_IsVmSocketUnsupported()
    {
        var url = VsockUrl();
        var exception = await Assert.ThrowsExactlyAsync<ListenerBindException>(
            async () => await new SocketListenerFactory(null).StartConnectionListenerAsync(url, TestContext.CancellationToken));

        Assert.AreEqual(ListenerBindFailure.VmSocketUnsupported, exception.Failure);
    }

    // ---- a real vsock, Linux only ----

    // The BCL's native socket shim converts only the families it knows, and AF_VSOCK (40) is not one of
    // them (dotnet/runtime pal_networking.c, TryConvertAddressFamilyPalToPlatform), so the listener makes the
    // descriptor through the C library and wraps it (VsockSocketFactory; ADR-0218, amendment 2). Here a kernel
    // without vsock (the socket call fails with EAFNOSUPPORT) or without vsock_loopback (the local CID cannot be
    // assigned) is Inconclusive, never a failure.
    private async Task<VmSocketConnectionListener> StartLocalVsockOrInconclusiveAsync()
    {
        var listenUrl = new ListenUrl("http", "localhost", 80)
        {
            VmSocket = VmSocketAddress.ForVsock(VmSocketAddress.LocalCid, VmSocketAddress.AnyPort),
        };

        try
        {
            return await VmSocketConnectionListener.StartAsync(listenUrl, null, TestContext.CancellationToken);
        }
        catch (ListenerBindException exception)
            when (exception.Failure is ListenerBindFailure.VmSocketFamilyUnavailable or ListenerBindFailure.AddressNotAvailable)
        {
            Assert.Inconclusive(
                $"vsock loopback is not usable here ({exception.Failure}: {exception.InnerException?.Message}); "
                + "the runtime may refuse AF_VSOCK 40 or the kernel lacks the vsock_loopback module (Linux 5.6 or later).");
            throw;
        }
    }

    [TestMethod]
    [OSCondition(OperatingSystems.Linux)]
    [TestCategory("Integration")]
    public async Task StartAsync_VsockLocalOnAnyPort_BindsAndReportsThePortTheKernelChose()
    {
        await using var listener = await StartLocalVsockOrInconclusiveAsync();

        var bound = (VmSocketPeer)listener.BoundEndPoints[0];

        Assert.AreEqual(VmSocketFamily.Vsock, bound.Family);
        Assert.AreEqual(VmSocketAddress.LocalCid, bound.Cid);
        Assert.AreNotEqual(VmSocketAddress.AnyPort, bound.Port);
    }

    [TestMethod]
    [OSCondition(OperatingSystems.Linux)]
    [TestCategory("Integration")]
    public async Task AcceptAsync_VsockLocalClient_ExchangesBytesBothWays()
    {
        await using var listener = await StartLocalVsockOrInconclusiveAsync();
        var bound = (VmSocketPeer)listener.BoundEndPoints[0];
        using var client = VsockSocketFactory.Create();

        await client.ConnectAsync(
            new VmSocketEndPoint(
                VmSocketAddress.ForVsock(VmSocketAddress.LocalCid, bound.Port), VmSocketBindRules.VsockAddressFamily, hidesFamilyFromSocket: true),
            TestContext.CancellationToken);
        await using var connection = await listener.AcceptAsync(TestContext.CancellationToken);
        await client.SendAsync(Encoding.ASCII.GetBytes("ping"), TestContext.CancellationToken);
        var received = new byte[4];
        var count = await connection.ReadAsync(received, TestContext.CancellationToken);
        await connection.WriteAsync(Encoding.ASCII.GetBytes("pong"), TestContext.CancellationToken);
        var reply = new byte[4];
        var replyCount = await client.ReceiveAsync(reply, TestContext.CancellationToken);

        Assert.AreEqual("ping", Encoding.ASCII.GetString(received, 0, count));
        Assert.AreEqual("pong", Encoding.ASCII.GetString(reply, 0, replyCount));
        Assert.IsInstanceOfType<VmSocketPeer>(connection.RemoteEndPoint);
        Assert.AreEqual(VmSocketAddress.LocalCid, ((VmSocketPeer)connection.RemoteEndPoint).Cid);
    }

    [TestMethod]
    public void CreateListeningSocket_ForAVsock_MakesTheSocketThroughTheVsockSeamAndBindsIt()
    {
        var made = 0;
        var address = VmSocketAddress.ForVsock(VmSocketAddress.LocalCid, 1);

        // A TCP socket cannot bind a vsock address, so the bind fails; what is shown is that the vsock seam made the
        // socket and that a failed bind disposes it.
        using var stand = new Socket(AddressFamily.InterNetwork, SocketType.Stream, ProtocolType.Tcp);
        Assert.Throws<SocketException>(() => VmSocketConnectionListener.CreateListeningSocket(address, () =>
        {
            made++;
            return stand;
        }));

        Assert.AreEqual(1, made);
        Assert.ThrowsExactly<ObjectDisposedException>(() => _ = stand.LocalEndPoint);
    }

    [TestMethod]
    public async Task StartAsync_VsockWhereTheRuntimeRefusesTheFamily_IsVmSocketFamilyUnavailable()
    {
        Socket RuntimeRefuses(VmSocketAddress address) => throw new SocketException((int)SocketError.AddressFamilyNotSupported);

        var exception = await Assert.ThrowsExactlyAsync<ListenerBindException>(
            async () => await VmSocketConnectionListener.StartAsync(
                VsockUrl(), null, TestContext.CancellationToken, null, false, true, RuntimeRefuses));

        Assert.AreEqual(ListenerBindFailure.VmSocketFamilyUnavailable, exception.Failure);
    }
    // ---- a real Hyper-V socket, Windows only ----

    [TestMethod]
    [OSCondition(OperatingSystems.Windows)]
    public async Task StartAsync_HyperVLoopbackWithATestService_BindsOrIsRefusedAsTheMachineSays()
    {
        var listenUrl = HyperVUrl(VmSocketAddress.LoopbackVmId);
        VmSocketConnectionListener listener;

        try
        {
            listener = await VmSocketConnectionListener.StartAsync(listenUrl, null, TestContext.CancellationToken);
        }
        catch (ListenerBindException exception)
            when (exception.Failure is ListenerBindFailure.VmSocketFamilyUnavailable or ListenerBindFailure.VmSocketServiceNotRegistered)
        {
            Assert.Inconclusive(
                $"Hyper-V sockets are not usable here ({exception.Failure}); register the service GUID under "
                + "HKLM\\SOFTWARE\\Microsoft\\Windows NT\\CurrentVersion\\Virtualization\\GuestCommunicationServices to run this for real.");
            return;
        }

        await using (listener)
        {
            Assert.HasCount(1, listener.BoundEndPoints);
            Assert.IsInstanceOfType<VmSocketPeer>(listener.BoundEndPoints[0]);
        }
    }

    [TestMethod]
    [OSCondition(OperatingSystems.Windows)]
    public async Task AcceptAsync_HyperVLoopbackClient_ExchangesBytesOrIsInconclusive()
    {
        var listenUrl = HyperVUrl(VmSocketAddress.LoopbackVmId);
        await using var listener = await StartOrInconclusiveAsync(listenUrl);
        using var client = new Socket(
            (AddressFamily)VmSocketBindRules.HyperVAddressFamily, SocketType.Stream, (ProtocolType)VmSocketBindRules.HyperVRawProtocol);

        try
        {
            await client.ConnectAsync(
                new VmSocketEndPoint(listenUrl.VmSocket!, VmSocketBindRules.HyperVAddressFamily), TestContext.CancellationToken);
        }
        catch (SocketException exception)
        {
            Assert.Inconclusive($"The loopback connect was refused ({exception.SocketErrorCode}); the test service GUID is not registered here, which may be why.");
        }

        await using var connection = await listener.AcceptAsync(TestContext.CancellationToken);
        await client.SendAsync(Encoding.ASCII.GetBytes("ping"), TestContext.CancellationToken);
        var received = new byte[4];
        var count = await connection.ReadAsync(received, TestContext.CancellationToken);

        Assert.AreEqual("ping", Encoding.ASCII.GetString(received, 0, count));
        Assert.IsInstanceOfType<VmSocketPeer>(connection.RemoteEndPoint);
    }

    [TestMethod]
    [OSCondition(OperatingSystems.Windows)]
    public async Task StartConnectionListenerAsync_HyperVListenUrl_ListensOnTheHyperVSocketOrIsInconclusive()
    {
        IConnectionListener listener;

        try
        {
            listener = await new SocketListenerFactory(null).StartConnectionListenerAsync(
                HyperVUrl(VmSocketAddress.LoopbackVmId), TestContext.CancellationToken);
        }
        catch (ListenerBindException exception)
            when (exception.Failure is ListenerBindFailure.VmSocketFamilyUnavailable or ListenerBindFailure.VmSocketServiceNotRegistered)
        {
            Assert.Inconclusive($"Hyper-V sockets are not usable here ({exception.Failure}).");
            return;
        }

        await using (listener)
        {
            Assert.IsInstanceOfType<VmSocketConnectionListener>(listener);
        }
    }

    [TestMethod]
    public void ReleaseSocket_DisposesTheSocket()
    {
        var socket = new Socket(AddressFamily.InterNetwork, SocketType.Stream, ProtocolType.Tcp);

        VmSocketConnectionListener.ReleaseSocket(socket);

        Assert.ThrowsExactly<ObjectDisposedException>(() => socket.Listen());
    }

    [TestMethod]
    public void BindAndListen_BindRefused_DisposesTheSocketAndRethrows()
    {
        var socket = new Socket(AddressFamily.InterNetwork, SocketType.Stream, ProtocolType.Tcp);
        var notThisMachines = new IPEndPoint(IPAddress.Parse("203.0.113.1"), 0);

        Assert.ThrowsExactly<SocketException>(() => VmSocketConnectionListener.BindAndListen(socket, notThisMachines));
        Assert.ThrowsExactly<ObjectDisposedException>(() => socket.Listen());
    }

    private async Task<VmSocketConnectionListener> StartOrInconclusiveAsync(ListenUrl listenUrl)
    {
        try
        {
            return await VmSocketConnectionListener.StartAsync(listenUrl, null, TestContext.CancellationToken);
        }
        catch (ListenerBindException exception)
            when (exception.Failure is ListenerBindFailure.VmSocketFamilyUnavailable or ListenerBindFailure.VmSocketServiceNotRegistered)
        {
            Assert.Inconclusive($"Hyper-V sockets are not usable here ({exception.Failure}).");
            throw;
        }
    }
}
