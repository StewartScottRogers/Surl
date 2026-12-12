using System.Net;
using Surl.Protocol.Abstractions;
using Surl.TunnelIp;

namespace Surl.Extended.Protocol.WireGuard;

[TestClass]
public sealed class WireGuardTunnelTests
{
    private static readonly IPAddress ClientAddress = IPAddress.Parse("10.77.0.2");
    private static readonly byte[] Request = "GET / HTTP/1.1\r\n\r\n"u8.ToArray();
    private static readonly byte[] Reply = "HTTP/1.1 200 OK\r\nContent-Length: 2\r\n\r\nok"u8.ToArray();

    private readonly RecordingExchangeLog log = new();
    private readonly RecordingSurlEventPublisher events = new();
    private readonly ManualTimeProvider clock = new();

    [TestMethod]
    [Timeout(10000)]
    public async Task Tunnel_ClientOpensTcpToAMappedPortAndWritesARequest_ReadsTheEchoServersReplyFromTransportData()
    {
        var (tunnel, client) = Create();
        await using var _t = tunnel;
        await using var listener = await tunnel.Listeners.StartConnectionListenerAsync(new ListenUrl("http", "10.77.0.1", 80), CancellationToken.None);
        await client.HandshakeAsync();

        var connection = await ConnectAsync(client, listener, 80);
        await client.SendTcpAsync(new TcpSegment(40000, 80, 1001, 0x1001, TcpFlags.Psh | TcpFlags.Ack, 65535, null, Request));
        var received = new byte[64];
        int count = await connection.ReadAsync(received, CancellationToken.None);
        await connection.WriteAsync(Reply, CancellationToken.None);

        CollectionAssert.AreEqual(Request, received[..count]);
        var segments = client.TakeSegments();
        CollectionAssert.AreEqual(Reply, segments.SelectMany(segment => segment.Payload.ToArray()).ToArray());
        Assert.AreEqual(new IPEndPoint(ClientAddress, 40000), connection.RemoteEndPoint);
        Assert.AreEqual(new IPEndPoint(IPAddress.Parse("10.77.0.1"), 80), connection.LocalEndPoint);
        Assert.AreEqual(TunnelSessionEvent.Established, events.Events.OfType<TunnelSessionEvent>().Single().State);
    }

    [TestMethod]
    [Timeout(10000)]
    public async Task Tunnel_SynToAnUnmappedInnerPort_GetsARstThroughTheTunnel()
    {
        var (tunnel, client) = Create();
        await using var _t = tunnel;
        await client.HandshakeAsync();

        await client.SendTcpAsync(new TcpSegment(40000, 81, 1000, 0, TcpFlags.Syn, 65535, 1460, default));

        var reset = client.TakeSegments().Single();
        Assert.AreEqual(TcpFlags.Rst | TcpFlags.Ack, reset.Flags);
        Assert.AreEqual(1001u, reset.Acknowledgement);
        Assert.AreEqual((ushort)81, reset.SourcePort);
    }

    [TestMethod]
    [Timeout(10000)]
    public async Task Dispose_EndsEveryTunnelConnectionAndSessionAndTellsTheClient()
    {
        var (tunnel, client) = Create();
        await using var listener = await tunnel.Listeners.StartConnectionListenerAsync(new ListenUrl("http", "10.77.0.1", 80), CancellationToken.None);
        await client.HandshakeAsync();
        var connection = await ConnectAsync(client, listener, 80);
        var pendingRead = connection.ReadAsync(new byte[8], CancellationToken.None).AsTask();

        await tunnel.DisposeAsync();
        await tunnel.DisposeAsync();

        await Assert.ThrowsExactlyAsync<IOException>(async () => await pendingRead);
        var reset = client.TakeSegments().Single();
        Assert.AreEqual(TcpFlags.Rst | TcpFlags.Ack, reset.Flags);
        Assert.AreEqual(0, tunnel.Server.SessionCount);
        var ended = events.Events.OfType<TunnelSessionEvent>().Last();
        Assert.AreEqual(TunnelSessionEvent.Ended, ended.State);
        Assert.AreEqual(2, ended.PacketsReceived);
        Assert.AreEqual(WireGuardTransportOutcome.UnknownSession, await client.SendIpAsync(TunnelClient.SamplePacket()));
    }

    [TestMethod]
    [Timeout(10000)]
    public async Task Receive_PacketFromAnAddressTheClientMayNotUse_IsDroppedWithoutAnAnswer()
    {
        var (tunnel, client) = Create();
        await using var _t = tunnel;
        await client.HandshakeAsync();

        var outcome = await client.SendTcpAsync(IPAddress.Parse("10.77.0.3"), new TcpSegment(40000, 81, 1000, 0, TcpFlags.Syn, 65535, null, default));

        Assert.AreEqual(WireGuardTransportOutcome.Delivered, outcome);
        Assert.IsEmpty(client.TakePackets());
    }

    [TestMethod]
    [Timeout(10000)]
    public async Task Receive_PacketThatIsNotIpv4_IsDroppedWithoutAnAnswer()
    {
        var (tunnel, client) = Create();
        await using var _t = tunnel;
        await client.HandshakeAsync();

        await client.SendIpAsync(new byte[19]);
        await client.SendIpAsync([.. new byte[] { 0x65 }, .. new byte[39]]);

        Assert.IsEmpty(client.TakePackets());
    }

    [TestMethod]
    [Timeout(10000)]
    public async Task Receive_ClientWithNoAddressRestriction_IsServedFromAnyAddress()
    {
        var (tunnel, client) = Create(restricted: false);
        await using var _t = tunnel;
        await client.HandshakeAsync();

        await client.SendTcpAsync(IPAddress.Parse("10.77.0.9"), new TcpSegment(40000, 81, 1000, 0, TcpFlags.Syn, 65535, null, default));

        Assert.AreEqual(TcpFlags.Rst | TcpFlags.Ack, client.TakeSegments().Single().Flags);
    }

    [TestMethod]
    [Timeout(10000)]
    public async Task Receive_PacketHandedOverForAnUnknownClient_IsDropped()
    {
        var (tunnel, client) = Create();
        await using var _t = tunnel;
        await client.HandshakeAsync();
        byte[] syn = Ipv4PacketWriter.Write(new Ipv4Packet(
            ClientAddress, TunnelClient.TunnelAddress, Ipv4Protocols.Tcp, 1, 64,
            TcpSegmentWriter.Write(new TcpSegment(40000, 81, 1000, 0, TcpFlags.Syn, 65535, null, default), ClientAddress, TunnelClient.TunnelAddress)));

        await tunnel.ReceivePacketAsync(WireGuardTestKit.Key(9), syn, CancellationToken.None);

        Assert.IsEmpty(client.TakePackets());
    }

    [TestMethod]
    [Timeout(10000)]
    public async Task Send_ToAnAddressNoClientMayUse_IsDropped()
    {
        var (tunnel, client) = Create();
        await using var _t = tunnel;
        await client.HandshakeAsync();
        await client.SendIpAsync([]);

        ((ITunnelPacketSink)tunnel).Send(IPAddress.Parse("10.77.0.9"), TunnelClient.SamplePacket());

        Assert.IsEmpty(client.TakePackets());
    }

    [TestMethod]
    [Timeout(10000)]
    public async Task Send_ToAnAddressTwoClientsCouldMatch_GoesToTheClientThatNamesIt()
    {
        var anyClient = WireGuardTestKit.Initiator(1, WireGuardTestKit.Key(9)).StaticPublicKey;
        var namedClient = WireGuardTestKit.Initiator(2, WireGuardTestKit.Key(9)).StaticPublicKey;
        var tunnel = NewTunnel([new WireGuardPeer(anyClient), new WireGuardPeer(namedClient, null, ClientAddress)]);
        await using var _t = tunnel;
        var any = new TunnelClient(tunnel, 1, IPAddress.Parse("10.77.0.5"), clock, log, events);
        var named = new TunnelClient(tunnel, 2, ClientAddress, clock, log, events);
        await any.HandshakeAsync();
        await named.HandshakeAsync();
        await any.SendIpAsync([]);
        await named.SendIpAsync([]);

        ((ITunnelPacketSink)tunnel).Send(ClientAddress, TunnelClient.SamplePacket());
        ((ITunnelPacketSink)tunnel).Send(IPAddress.Parse("10.77.0.7"), TunnelClient.SamplePacket());

        Assert.HasCount(1, named.TakePackets());
        Assert.HasCount(1, any.TakePackets());
    }

    [TestMethod]
    [Timeout(10000)]
    public async Task Send_WhenTheFlowFails_IsALostPacketAndNothingEscapes()
    {
        var (tunnel, client) = Create();
        await using var _t = tunnel;
        await client.HandshakeAsync();
        await client.SendIpAsync([]);
        tunnel.Server.FindSession(client.PeerIndex)!.ReplyPath =
            new WireGuardReplyPath(new ThrowingSendFlow(), client.Context());

        ((ITunnelPacketSink)tunnel).Send(ClientAddress, TunnelClient.SamplePacket());

        Assert.IsEmpty(client.TakePackets());
    }

    [TestMethod]
    public void Constructor_NullArguments_Throw()
    {
        Assert.ThrowsExactly<ArgumentNullException>(() => new WireGuardTunnel(
            WireGuardTestKit.Key(7), null!, new FixedWireGuardRandom(), IPAddress.Parse("10.77.0.1"), clock, new CountingIdentifierRandom()));
        Assert.ThrowsExactly<ArgumentNullException>(() => new WireGuardTunnel(
            WireGuardTestKit.Key(7), [], new FixedWireGuardRandom(), null!, clock, new CountingIdentifierRandom()));
    }

    [TestMethod]
    public void Peer_ClientAddress_IsKeptAndMustBeIpv4()
    {
        var peer = new WireGuardPeer(WireGuardTestKit.Key(1), null, ClientAddress);

        Assert.AreEqual(ClientAddress, peer.ClientAddress);
        Assert.IsNull(new WireGuardPeer(WireGuardTestKit.Key(1)).ClientAddress);
        Assert.ThrowsExactly<ArgumentException>(() => new WireGuardPeer(WireGuardTestKit.Key(1), null, IPAddress.IPv6Loopback));
    }

    [TestMethod]
    [Timeout(10000)]
    public async Task EndSessions_SessionNeverConfirmed_ForgetsItWithoutAnEvent()
    {
        var (tunnel, client) = Create();
        await using var _t = tunnel;
        await client.HandshakeAsync();

        tunnel.Server.EndSessions();
        Assert.IsEmpty(events.Events.OfType<TunnelSessionEvent>());
        Assert.AreEqual(0, tunnel.Server.SessionCount);
    }

    private (WireGuardTunnel Tunnel, TunnelClient Client) Create(bool restricted = true)
    {
        IPAddress? address = restricted ? ClientAddress : null;
        var tunnel = NewTunnel([new WireGuardPeer(WireGuardTestKit.Initiator(1, WireGuardTestKit.Key(9)).StaticPublicKey, null, address)]);

        return (tunnel, new TunnelClient(tunnel, 1, ClientAddress, clock, log, events));
    }

    private WireGuardTunnel NewTunnel(IEnumerable<WireGuardPeer> peers) =>
        new(WireGuardTestKit.Key(7), peers, new FixedWireGuardRandom(5, 6, 7), IPAddress.Parse("10.77.0.1"), clock, new CountingIdentifierRandom());

    private static async Task<IConnection> ConnectAsync(TunnelClient client, IConnectionListener listener, ushort port)
    {
        await client.SendTcpAsync(new TcpSegment(40000, port, 1000, 0, TcpFlags.Syn, 65535, 1460, default));
        var synAck = client.TakeSegments().Single();
        await client.SendTcpAsync(new TcpSegment(40000, port, 1001, synAck.Sequence + 1, TcpFlags.Ack, 65535, null, default));

        return await listener.AcceptAsync(CancellationToken.None);
    }
}
