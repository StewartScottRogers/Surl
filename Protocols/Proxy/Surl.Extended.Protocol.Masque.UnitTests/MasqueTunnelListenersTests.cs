using System.Buffers.Binary;
using System.Collections.Concurrent;
using System.Net;
using System.Text;
using Surl.Protocol.Abstractions;
using Surl.TunnelIp;
using RunningTunnel = Surl.Extended.Protocol.Masque.MasqueIpTunnelTests.RunningTunnel;

namespace Surl.Extended.Protocol.Masque;

/// <summary>BL-2800: listen URLs whose host is the proxy address, served to TCP connections made inside a CONNECT-IP tunnel by a hand-written client.</summary>
[TestClass]
public sealed class MasqueTunnelListenersTests
{
    private static readonly IPAddress Proxy = IPAddress.Parse(UnitTestIpPackets.Proxy);
    private static readonly IPAddress Client = IPAddress.Parse(UnitTestIpPackets.Client);

    public TestContext TestContext { get; set; } = null!;

    private CancellationToken Token => TestContext.CancellationToken;

    private static MasqueTunnelListeners Create(MasqueIpSettings? settings = null) =>
        new(settings ?? MasqueIpSettings.Default, new ManualTimeProvider(new DateTimeOffset(2026, 12, 12, 12, 0, 0, TimeSpan.Zero)), new UnitTestCountingIdentifierRandom());

    private static Task<IConnectionListener> Listen(MasqueTunnelListeners listeners, string host, int port, string scheme = "http") =>
        listeners.StartConnectionListenerAsync(new ListenUrl(scheme, host, port), CancellationToken.None).AsTask();

    [TestMethod]
    [Timeout(30000)]
    public async Task Tunnel_ClientConnectsToAServedPort_ReadsTheServersReplyAndTheServerSeesTheInnerClient()
    {
        var listeners = Create();
        await using var listener = await Listen(listeners, "10.78.0.1", 80);
        await using var run = RunningTunnel.Start(Token, listeners: listeners);
        var client = new UnitTestTunnelTcpClient(run.Stream, Client, Proxy, Token);

        await client.ConnectAsync(80);
        var connection = await listener.AcceptAsync(Token);
        client.SendData("GET / HTTP/1.1\r\n\r\n"u8.ToArray());
        var buffer = new byte[64];
        var count = await connection.ReadAsync(buffer, Token);
        await connection.WriteAsync("HTTP/1.1 200 OK\r\n\r\n"u8.ToArray(), Token);

        Assert.AreEqual("GET / HTTP/1.1\r\n\r\n", Encoding.ASCII.GetString(buffer, 0, count));
        Assert.AreEqual("HTTP/1.1 200 OK\r\n\r\n", Encoding.ASCII.GetString(await client.ReadDataAsync()));
        Assert.AreEqual(new IPEndPoint(Client, 40000), connection.RemoteEndPoint);
        Assert.AreEqual(new IPEndPoint(Proxy, 80), connection.LocalEndPoint);
    }

    [TestMethod]
    [Timeout(30000)]
    public async Task Tunnel_ClientConnectsToAPortNobodyServes_IsAnsweredWithARst()
    {
        var listeners = Create();
        await using var listener = await Listen(listeners, "10.78.0.1", 80);
        await using var run = RunningTunnel.Start(Token, listeners: listeners);
        var client = new UnitTestTunnelTcpClient(run.Stream, Client, Proxy, Token);

        var answer = await client.SendSynAsync(81);

        Assert.AreEqual(TcpFlags.Rst | TcpFlags.Ack, answer.Flags);
        Assert.AreEqual(1001u, answer.Acknowledgement);
        Assert.AreEqual((ushort)81, answer.SourcePort);
    }

    [TestMethod]
    [Timeout(30000)]
    public async Task Tunnel_NothingBound_RefusesTcpAsItDidBeforeListenUrlsWereServed()
    {
        await using var run = RunningTunnel.Start(Token, listeners: Create());

        run.Stream.QueueDatagram([0, .. UnitTestIpPackets.Ipv4(6, UnitTestIpPackets.Client, UnitTestIpPackets.Proxy, new byte[20])]);
        var reply = Ipv4PacketReader.Read((await run.Stream.NextSentAsync(Token))[1..]).Packet!;

        Assert.AreEqual(Ipv4Protocols.Icmp, reply.Protocol);
        Assert.AreEqual(3, reply.Payload.Span[0], "Destination unreachable.");
        Assert.AreEqual(13, reply.Payload.Span[1], "Administratively prohibited.");
    }

    [TestMethod]
    [Timeout(30000)]
    public async Task Tunnel_PortBoundAfterTheSessionOpened_IsServedToThatSession()
    {
        var listeners = Create();
        await using var run = RunningTunnel.Start(Token, listeners: listeners);
        await using var listener = await Listen(listeners, "10.78.0.1", 8080);
        var client = new UnitTestTunnelTcpClient(run.Stream, Client, Proxy, Token);

        await client.ConnectAsync(8080);
        var connection = await listener.AcceptAsync(Token);

        Assert.AreEqual(new IPEndPoint(Client, 40000), connection.RemoteEndPoint);
    }

    [TestMethod]
    [Timeout(30000)]
    public async Task Tunnel_Ipv6ProxyAddress_ServesTheListenUrlOnTheIpv6Address()
    {
        var settings = MasqueIpSettings.DefaultWithIpv6;
        var listeners = Create(settings);
        await using var listener = await Listen(listeners, "fd78::1", 443, "https");
        await using var run = RunningTunnel.Start(Token, ipSettings: settings, listeners: listeners);
        var client = new UnitTestTunnelTcpClient(run.Stream, settings.ClientAddressV6!, settings.ProxyAddressV6!, Token);

        await client.ConnectAsync(443);
        var connection = await listener.AcceptAsync(Token);
        client.SendData([1, 2, 3]);
        var buffer = new byte[8];
        var count = await connection.ReadAsync(buffer, Token);

        CollectionAssert.AreEqual(new byte[] { 1, 2, 3 }, buffer[..count]);
        Assert.AreEqual(new IPEndPoint(settings.ClientAddressV6!, 40000), connection.RemoteEndPoint);
    }

    [TestMethod]
    [Timeout(30000)]
    public async Task Tunnel_AFileWrittenOverLoopbackIsReadInsideTheTunnel_BecauseOneServerSharesItsStoreAcrossListenUrls()
    {
        var store = new UnitTestLineStoreServer();
        var listeners = Create();
        await using var listener = await Listen(listeners, "10.78.0.1", 80);
        await using var run = RunningTunnel.Start(Token, listeners: listeners);
        var client = new UnitTestTunnelTcpClient(run.Stream, Client, Proxy, Token);
        await client.ConnectAsync(80);
        var tunnelled = await listener.AcceptAsync(Token);
        var loopback = new InMemoryConnection([Encoding.ASCII.GetBytes("PUT report.txt hello\n")], peerHalfClosesWhenExhausted: true);

        await store.ServeAsync(loopback, Token);
        client.SendData(Encoding.ASCII.GetBytes("GET report.txt\n"));
        await store.ServeAsync(tunnelled, Token);

        Assert.AreEqual("OK\n", Encoding.ASCII.GetString(loopback.WrittenBytes));
        Assert.AreEqual("hello\n", Encoding.ASCII.GetString(await client.ReadDataAsync()));
    }

    [TestMethod]
    [Timeout(30000)]
    public async Task Tunnel_Ends_ResetsItsConnectionsAndLeavesThePortBound()
    {
        var listeners = Create();
        await using var listener = await Listen(listeners, "10.78.0.1", 80);
        var run = RunningTunnel.Start(Token, listeners: listeners);
        var client = new UnitTestTunnelTcpClient(run.Stream, Client, Proxy, Token);
        await client.ConnectAsync(80);
        var connection = await listener.AcceptAsync(Token);

        await run.DisposeAsync();

        await Assert.ThrowsExactlyAsync<IOException>(async () => await connection.ReadAsync(new byte[8], Token));
        await using var again = RunningTunnel.Start(Token, listeners: listeners);
        var second = new UnitTestTunnelTcpClient(again.Stream, Client, Proxy, Token);
        await second.ConnectAsync(80);
        Assert.IsNotNull(await listener.AcceptAsync(Token));
    }

    [TestMethod]
    [Timeout(30000)]
    public async Task Listener_Disposed_FreesThePortResetsWaitingConnectionsAndAnswersLaterSynsWithARst()
    {
        var listeners = Create();
        var listener = await Listen(listeners, "10.78.0.1", 80);
        await using var other = await Listen(listeners, "10.78.0.1", 81);
        await using var run = RunningTunnel.Start(Token, listeners: listeners);
        var client = new UnitTestTunnelTcpClient(run.Stream, Client, Proxy, Token);
        await client.ConnectAsync(80);
        await ((MasqueTunnelConnectionListener)listener).WaitForConnectionAsync(Token);

        await listener.DisposeAsync();
        await listener.DisposeAsync();
        var waitingReset = await client.NextSegmentAsync();
        var answer = await new UnitTestTunnelTcpClient(run.Stream, Client, Proxy, Token, clientPort: 40001).SendSynAsync(80);

        Assert.IsTrue(waitingReset.Flags.HasFlag(TcpFlags.Rst), "The connection still waiting to be accepted is reset.");
        Assert.AreEqual(TcpFlags.Rst | TcpFlags.Ack, answer.Flags);
        await Assert.ThrowsExactlyAsync<ObjectDisposedException>(async () => await listener.AcceptAsync(Token));
        await using var rebound = await Listen(listeners, "10.78.0.1", 80);
    }

    [TestMethod]
    public async Task StartConnectionListener_PortZero_TakesTheLowestFreePortFrom49152Up()
    {
        var listeners = Create();
        await using var named = await Listen(listeners, "10.78.0.1", 49152);

        await using var first = await Listen(listeners, "10.78.0.1", 0);
        await using var second = await Listen(listeners, "10.78.0.1", 0, "ftp");

        Assert.AreEqual(49153, first.ListenUrl.BoundPort);
        Assert.AreEqual(49154, second.ListenUrl.BoundPort);
        Assert.AreEqual(new IPEndPoint(Proxy, 49153), first.BoundEndPoints.Single());
    }

    [TestMethod]
    public async Task StartConnectionListener_PortServedOrEveryEphemeralPortTaken_FailsWithAddressInUse()
    {
        var listeners = Create();
        await using var first = await Listen(listeners, "10.78.0.1", 80);
        var taken = await Assert.ThrowsExactlyAsync<ListenerBindException>(async () => await Listen(listeners, "10.78.0.1", 80));
        for (var port = (int)MasqueTunnelListeners.FirstEphemeralPort; port <= ushort.MaxValue; port++)
        {
            _ = await Listen(listeners, "10.78.0.1", port);
        }

        var exhausted = await Assert.ThrowsExactlyAsync<ListenerBindException>(async () => await Listen(listeners, "10.78.0.1", 0));

        Assert.AreEqual(ListenerBindFailure.AddressInUse, taken.Failure);
        Assert.AreEqual(new IPEndPoint(Proxy, 80), taken.EndPoint);
        Assert.AreEqual(ListenerBindFailure.AddressInUse, exhausted.Failure);
    }

    [TestMethod]
    [DataRow("127.0.0.1")]
    [DataRow("localhost")]
    [DataRow("10.78.0.2")]
    [DataRow("fd78::1")]
    public async Task StartConnectionListener_HostThatIsNotAProxyAddress_IsRefused(string host)
    {
        var listeners = Create();

        var failure = await Assert.ThrowsExactlyAsync<ListenerBindException>(async () => await Listen(listeners, host, 80));

        Assert.AreEqual(ListenerBindFailure.AddressNotAvailable, failure.Failure);
        Assert.IsFalse(listeners.IsTunnelHost(host));
    }

    [TestMethod]
    public void IsTunnelHost_BothProxyAddressesOfADualStackTunnel_AreTrue()
    {
        var listeners = Create(MasqueIpSettings.DefaultWithIpv6);

        Assert.IsTrue(listeners.IsTunnelHost("10.78.0.1"));
        Assert.IsTrue(listeners.IsTunnelHost("fd78::1"));
    }

    [TestMethod]
    public async Task StartDatagramListener_OnTheProxyAddress_IsRefused()
    {
        var listeners = Create();

        var failure = await Assert.ThrowsExactlyAsync<ListenerBindException>(
            async () => await listeners.StartDatagramListenerAsync(new ListenUrl("tftp", "10.78.0.1", 69), CancellationToken.None));

        Assert.AreEqual(ListenerBindFailure.AddressNotAvailable, failure.Failure);
    }

    [TestMethod]
    public async Task Members_NullArguments_Throw()
    {
        var listeners = Create();

        await Assert.ThrowsExactlyAsync<ArgumentNullException>(async () => await listeners.StartConnectionListenerAsync(null!, CancellationToken.None));
        await Assert.ThrowsExactlyAsync<ArgumentNullException>(async () => await listeners.StartDatagramListenerAsync(null!, CancellationToken.None));
        Assert.ThrowsExactly<ArgumentNullException>(() => new MasqueTunnelListeners(null!, TimeProvider.System, new UnitTestCountingIdentifierRandom()));
        Assert.ThrowsExactly<ArgumentNullException>(() => new MasqueTunnelListeners(MasqueIpSettings.Default, null!, new UnitTestCountingIdentifierRandom()));
        Assert.ThrowsExactly<ArgumentNullException>(() => new MasqueTunnelListeners(MasqueIpSettings.Default, TimeProvider.System, null!));
    }
}

/// <summary>A source of TCP initial sequence numbers that gives 0x1000, 0x2000 and so on.</summary>
internal sealed class UnitTestCountingIdentifierRandom : IIdentifierRandom
{
    private uint next = 0x1000;

    public void NextBytes(Span<byte> destination)
    {
        BinaryPrimitives.WriteUInt32BigEndian(destination, next);
        next += 0x1000;
    }
}

/// <summary>One server that keeps one store, whatever listen URL a connection came in on: <c>PUT name text</c> answers <c>OK</c>, <c>GET name</c> answers the text.</summary>
internal sealed class UnitTestLineStoreServer
{
    private readonly ConcurrentDictionary<string, string> files = new();

    public async Task ServeAsync(IConnection connection, CancellationToken cancellationToken)
    {
        var buffer = new byte[256];
        var count = await connection.ReadAsync(buffer, cancellationToken);
        var words = Encoding.ASCII.GetString(buffer, 0, count).TrimEnd('\n').Split(' ');
        if (words[0] == "PUT")
        {
            files[words[1]] = words[2];
            await connection.WriteAsync("OK\n"u8.ToArray(), cancellationToken);
            return;
        }

        await connection.WriteAsync(Encoding.ASCII.GetBytes(files[words[1]] + "\n"), cancellationToken);
    }
}
