using System.Net;
using Surl.Protocol.Abstractions;
using RunningTunnel = Surl.Extended.Protocol.Masque.MasqueIpTunnelTests.RunningTunnel;

namespace Surl.Extended.Protocol.Masque;

/// <summary>BL-2882: datagram listen URLs whose host is the tunnel address, served to UDP datagrams sent inside a CONNECT-IP tunnel by a hand-written client.</summary>
[TestClass]
public sealed class MasqueTunnelDatagramListenersTests
{
    private const byte DestinationUnreachable = 3;
    private const byte PortUnreachable = 3;
    private const byte Icmpv6DestinationUnreachable = 1;
    private const byte Icmpv6PortUnreachable = 4;
    private static readonly IPAddress Proxy = IPAddress.Parse(UnitTestIpPackets.Proxy);
    private static readonly IPAddress Client = IPAddress.Parse(UnitTestIpPackets.Client);

    public TestContext TestContext { get; set; } = null!;

    private CancellationToken Token => TestContext.CancellationToken;

    private static MasqueTunnelListeners Create(MasqueIpSettings? settings = null) =>
        new(settings ?? MasqueIpSettings.Default, new ManualTimeProvider(new DateTimeOffset(2026, 12, 12, 12, 0, 0, TimeSpan.Zero)), new UnitTestCountingIdentifierRandom());

    private static Task<IDatagramListener> Listen(MasqueTunnelListeners listeners, string host, int port, string scheme = "tftp") =>
        listeners.StartDatagramListenerAsync(new ListenUrl(scheme, host, port), CancellationToken.None).AsTask();

    [TestMethod]
    [Timeout(30000)]
    public async Task Tunnel_ClientSendsADatagramToABoundPort_ServerSeesTheFlowAndItsReplyComesBackAsAnIpPacket()
    {
        var listeners = Create();
        await using var listener = await Listen(listeners, "10.78.0.1", 69);
        await using var run = RunningTunnel.Start(Token, listeners: listeners);
        var client = new UnitTestTunnelUdpClient(run.Stream, Client, Proxy, Token);

        client.Send(69, [1, 2, 3]);
        await using var flow = await listener.AcceptFlowAsync(Token);
        await flow.SendAsync(new byte[] { 9, 8 }, Token);
        var reply = await client.NextDatagramAsync();
        client.Send(69, [4]);

        CollectionAssert.AreEqual(new byte[] { 1, 2, 3 }, flow.FirstDatagram.ToArray());
        CollectionAssert.AreEqual(new byte[] { 4 }, (await flow.ReceiveAsync(Token)).ToArray());
        Assert.AreEqual(new IPEndPoint(Client, 40000), flow.RemoteEndPoint);
        Assert.AreEqual(new IPEndPoint(Proxy, 69), flow.LocalEndPoint);
        Assert.AreEqual((ushort)69, reply.SourcePort);
        Assert.AreEqual((ushort)40000, reply.DestinationPort);
        CollectionAssert.AreEqual(new byte[] { 9, 8 }, reply.Payload.ToArray());
    }

    [TestMethod]
    [Timeout(30000)]
    public async Task Tunnel_Ipv6ClientSendsADatagramToABoundPort_ServerSeesTheFlowAndItsReplyComesBackAsAnIpv6Packet()
    {
        var settings = MasqueIpSettings.DefaultWithIpv6;
        var listeners = Create(settings);
        await using var listener = await Listen(listeners, "fd78::1", 53, "dns");
        await using var run = RunningTunnel.Start(Token, ipSettings: settings, listeners: listeners);
        var client = new UnitTestTunnelUdpClient(run.Stream, settings.ClientAddressV6!, settings.TunnelAddressV6!, Token);

        client.Send(53, [5, 6]);
        await using var flow = await listener.AcceptFlowAsync(Token);
        await flow.SendAsync(new byte[] { 7 }, Token);
        var reply = await client.NextDatagramAsync();

        CollectionAssert.AreEqual(new byte[] { 5, 6 }, flow.FirstDatagram.ToArray());
        Assert.AreEqual(new IPEndPoint(settings.ClientAddressV6!, 40000), flow.RemoteEndPoint);
        Assert.AreEqual((ushort)53, reply.SourcePort);
        CollectionAssert.AreEqual(new byte[] { 7 }, reply.Payload.ToArray());
    }

    [TestMethod]
    [Timeout(30000)]
    public async Task Tunnel_DatagramToAnUnboundPort_IsAnsweredWithIcmpPortUnreachable()
    {
        var listeners = Create();
        await using var listener = await Listen(listeners, "10.78.0.1", 69);
        await using var run = RunningTunnel.Start(Token, listeners: listeners);
        var client = new UnitTestTunnelUdpClient(run.Stream, Client, Proxy, Token);

        client.Send(70, [1]);

        Assert.AreEqual((DestinationUnreachable, PortUnreachable), await client.NextIcmpAsync());
    }

    [TestMethod]
    [Timeout(30000)]
    public async Task Tunnel_Ipv6DatagramToAnUnboundPort_IsAnsweredWithIcmpv6PortUnreachable()
    {
        var settings = MasqueIpSettings.DefaultWithIpv6;
        var listeners = Create(settings);
        await using var listener = await Listen(listeners, "fd78::1", 53);
        await using var run = RunningTunnel.Start(Token, ipSettings: settings, listeners: listeners);
        var client = new UnitTestTunnelUdpClient(run.Stream, settings.ClientAddressV6!, settings.TunnelAddressV6!, Token);

        client.Send(54, [1]);

        Assert.AreEqual((Icmpv6DestinationUnreachable, Icmpv6PortUnreachable), await client.NextIcmpAsync());
    }

    [TestMethod]
    [Timeout(30000)]
    public async Task Tunnel_NoDatagramListenUrlBound_AnswersUdpToTheTunnelAddressWithPortUnreachableAsBefore()
    {
        var listeners = Create();
        await using var tcp = await listeners.StartConnectionListenerAsync(new ListenUrl("http", "10.78.0.1", 80), CancellationToken.None);
        await using var run = RunningTunnel.Start(Token, listeners: listeners);
        var client = new UnitTestTunnelUdpClient(run.Stream, Client, Proxy, Token);

        client.Send(80, [1]);

        Assert.AreEqual((DestinationUnreachable, PortUnreachable), await client.NextIcmpAsync());
    }

    [TestMethod]
    [Timeout(30000)]
    public async Task Tunnel_PortBoundAfterTheSessionOpened_IsServedToThatSession()
    {
        var listeners = Create();
        await using var run = RunningTunnel.Start(Token, listeners: listeners);
        await using var listener = await Listen(listeners, "10.78.0.1", 69);
        var client = new UnitTestTunnelUdpClient(run.Stream, Client, Proxy, Token);

        client.Send(69, [1]);

        Assert.AreEqual(new IPEndPoint(Client, 40000), (await listener.AcceptFlowAsync(Token)).RemoteEndPoint);
    }

    [TestMethod]
    [Timeout(30000)]
    public async Task Tunnel_TwoClientsInTwoTunnels_FeedOneQueueAndEachGetsItsOwnReply()
    {
        var listeners = Create();
        await using var listener = await Listen(listeners, "10.78.0.1", 69);
        await using var first = RunningTunnel.Start(Token, listeners: listeners);
        await using var second = RunningTunnel.Start(Token, listeners: listeners);
        var firstClient = new UnitTestTunnelUdpClient(first.Stream, Client, Proxy, Token);
        var secondClient = new UnitTestTunnelUdpClient(second.Stream, Client, Proxy, Token, clientPort: 40001);

        firstClient.Send(69, [1]);
        await using var firstFlow = await listener.AcceptFlowAsync(Token);
        secondClient.Send(69, [2]);
        await using var secondFlow = await listener.AcceptFlowAsync(Token);
        await secondFlow.SendAsync(new byte[] { 22 }, Token);
        await firstFlow.SendAsync(new byte[] { 11 }, Token);

        Assert.AreEqual((ushort)40000, (await firstClient.NextDatagramAsync()).DestinationPort);
        Assert.AreEqual((ushort)40001, (await secondClient.NextDatagramAsync()).DestinationPort);
    }

    [TestMethod]
    [Timeout(30000)]
    public async Task Tunnel_TcpAndUdpOnTheSamePortNumber_AreServedSeparately()
    {
        var listeners = Create();
        await using var tcp = await listeners.StartConnectionListenerAsync(new ListenUrl("http", "10.78.0.1", 69), CancellationToken.None);
        await using var udp = await Listen(listeners, "10.78.0.1", 69);
        await using var run = RunningTunnel.Start(Token, listeners: listeners);
        var tcpClient = new UnitTestTunnelTcpClient(run.Stream, Client, Proxy, Token);
        var udpClient = new UnitTestTunnelUdpClient(run.Stream, Client, Proxy, Token, clientPort: 40001);

        await tcpClient.ConnectAsync(69);
        udpClient.Send(69, [1]);

        Assert.AreEqual(new IPEndPoint(Client, 40000), (await tcp.AcceptAsync(Token)).RemoteEndPoint);
        Assert.AreEqual(new IPEndPoint(Client, 40001), (await udp.AcceptFlowAsync(Token)).RemoteEndPoint);
    }

    [TestMethod]
    [Timeout(30000)]
    public async Task Tunnel_Ends_EndsItsFlowsAndLeavesThePortBound()
    {
        var listeners = Create();
        await using var listener = await Listen(listeners, "10.78.0.1", 69);
        var run = RunningTunnel.Start(Token, listeners: listeners);
        new UnitTestTunnelUdpClient(run.Stream, Client, Proxy, Token).Send(69, [1]);
        var flow = await listener.AcceptFlowAsync(Token);

        await run.DisposeAsync();

        await Assert.ThrowsExactlyAsync<ObjectDisposedException>(async () => await flow.SendAsync(new byte[] { 1 }, Token));
        await using var again = RunningTunnel.Start(Token, listeners: listeners);
        new UnitTestTunnelUdpClient(again.Stream, Client, Proxy, Token).Send(69, [2]);
        Assert.IsNotNull(await listener.AcceptFlowAsync(Token));
    }

    [TestMethod]
    [Timeout(30000)]
    public async Task Listener_Disposed_FreesThePortEndsWaitingFlowsAndAnswersLaterDatagramsWithPortUnreachable()
    {
        var listeners = Create();
        var listener = await Listen(listeners, "10.78.0.1", 69);
        await using var other = await Listen(listeners, "10.78.0.1", 70);
        await using var run = RunningTunnel.Start(Token, listeners: listeners);
        var client = new UnitTestTunnelUdpClient(run.Stream, Client, Proxy, Token);
        client.Send(69, [1]);
        await ((MasqueTunnelDatagramListener)listener).WaitForFlowAsync(Token);

        await listener.DisposeAsync();
        await listener.DisposeAsync();
        client.Send(69, [2]);

        Assert.AreEqual((DestinationUnreachable, PortUnreachable), await client.NextIcmpAsync());
        await Assert.ThrowsExactlyAsync<ObjectDisposedException>(async () => await listener.AcceptFlowAsync(Token));
        await using var rebound = await Listen(listeners, "10.78.0.1", 69);
    }

    [TestMethod]
    public async Task StartDatagramListener_PortZero_TakesTheLowestFreeUdpPortFrom49152UpWhateverTcpHolds()
    {
        var listeners = Create();
        await using var tcp = await listeners.StartConnectionListenerAsync(new ListenUrl("http", "10.78.0.1", 49152), CancellationToken.None);
        await using var named = await Listen(listeners, "10.78.0.1", 49153);

        await using var first = await Listen(listeners, "10.78.0.1", 0);
        await using var second = await Listen(listeners, "10.78.0.1", 0, "dns");

        Assert.AreEqual(49152, first.ListenUrl.BoundPort);
        Assert.AreEqual(49154, second.ListenUrl.BoundPort);
        Assert.AreEqual(new IPEndPoint(Proxy, 49152), first.BoundEndPoints.Single());
    }

    [TestMethod]
    public async Task StartDatagramListener_PortServedOrEveryEphemeralPortTaken_FailsWithAddressInUse()
    {
        var listeners = Create();
        await using var first = await Listen(listeners, "10.78.0.1", 69);
        var taken = await Assert.ThrowsExactlyAsync<ListenerBindException>(async () => await Listen(listeners, "10.78.0.1", 69));
        for (var port = (int)MasqueTunnelListeners.FirstEphemeralPort; port <= ushort.MaxValue; port++)
        {
            _ = await Listen(listeners, "10.78.0.1", port);
        }

        var exhausted = await Assert.ThrowsExactlyAsync<ListenerBindException>(async () => await Listen(listeners, "10.78.0.1", 0));

        Assert.AreEqual(ListenerBindFailure.AddressInUse, taken.Failure);
        Assert.AreEqual(new IPEndPoint(Proxy, 69), taken.EndPoint);
        Assert.AreEqual(ListenerBindFailure.AddressInUse, exhausted.Failure);
    }

    [TestMethod]
    [DataRow("127.0.0.1")]
    [DataRow("localhost")]
    [DataRow("10.78.0.2")]
    [DataRow("fd78::1")]
    public async Task StartDatagramListener_HostThatIsNotATunnelAddress_IsRefused(string host)
    {
        var listeners = Create();

        var failure = await Assert.ThrowsExactlyAsync<ListenerBindException>(async () => await Listen(listeners, host, 69));

        Assert.AreEqual(ListenerBindFailure.AddressNotAvailable, failure.Failure);
    }
}
