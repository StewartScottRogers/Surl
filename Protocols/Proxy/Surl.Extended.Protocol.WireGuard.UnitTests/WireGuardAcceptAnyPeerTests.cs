using System.Net;
using Surl.Protocol.Abstractions;
using Surl.TunnelIp;

namespace Surl.Extended.Protocol.WireGuard;

/// <summary>An unlisted client with <c>--wireguard-accept-any-peer</c> (ADR-0219 decision 3, BL-2905): it handshakes, and the tunnel learns its inner address.</summary>
[TestClass]
public sealed class WireGuardAcceptAnyPeerTests
{
    private static readonly IPAddress ClientAddress = IPAddress.Parse("10.77.0.2");

    private readonly RecordingExchangeLog log = new();
    private readonly RecordingSurlEventPublisher events = new();
    private readonly ManualTimeProvider clock = new();

    [TestMethod]
    public async Task Answer_UnlistedKeyOnAServerThatAcceptsAnyPeer_IsAnsweredAndPublishesAnAcceptedLogin()
    {
        var server = new WireGuardProtocolServer(WireGuardTestKit.Key(7), [], new FixedWireGuardRandom(5, 6, 7, 8)) { AcceptsAnyPeer = true };
        var stranger = WireGuardTestKit.Initiator(2, server.PublicKey);
        byte[] initiation = WireGuardTestKit.Initiation(stranger, WireGuardTestKit.Epoch, 1, server.PublicKey);
        var flow = new ScriptedDatagramFlow(initiation);

        var outcome = await server.AnswerAsync(initiation, flow, WireGuardTestKit.Context(log, events, null));

        Assert.AreEqual(WireGuardInitiationOutcome.Answered, outcome);
        Assert.IsTrue(((LoginJudgedEvent)events.Events.Single()).IsAccepted);
        Assert.AreEqual(1, server.SessionCount);
    }

    [TestMethod]
    [Timeout(10000)]
    public async Task Tunnel_UnlistedClient_IsServedFromItsAddressAndAnsweredThere()
    {
        await using var tunnel = NewTunnel([], acceptAnyPeer: true);
        var client = new TunnelClient(tunnel, 2, ClientAddress, clock, log, events);
        await client.HandshakeAsync();

        await client.SendTcpAsync(new TcpSegment(40000, 81, 1000, 0, TcpFlags.Syn, 65535, null, default));

        Assert.AreEqual(TcpFlags.Rst | TcpFlags.Ack, client.TakeSegments().Single().Flags);
    }

    [TestMethod]
    [Timeout(10000)]
    public async Task Send_ToALearnedAddress_GoesToItsClientAndOtherAddressesToTheFirstClientWithNoAddress()
    {
        var listed = WireGuardTestKit.Initiator(1, WireGuardTestKit.Key(9)).StaticPublicKey;
        await using var tunnel = NewTunnel([new WireGuardPeer(listed)], acceptAnyPeer: true);
        var anyone = new TunnelClient(tunnel, 1, IPAddress.Parse("10.77.0.5"), clock, log, events);
        var stranger = new TunnelClient(tunnel, 2, ClientAddress, clock, log, events);
        await anyone.HandshakeAsync();
        await stranger.HandshakeAsync();
        await anyone.SendIpAsync([]);
        await stranger.SendIpAsync([]);
        await stranger.SendTcpAsync(new TcpSegment(40000, 81, 1000, 0, TcpFlags.Syn, 65535, null, default));
        stranger.TakeSegments();

        ((ITunnelPacketSink)tunnel).Send(ClientAddress, TunnelClient.SamplePacket());
        ((ITunnelPacketSink)tunnel).Send(IPAddress.Parse("10.77.0.7"), TunnelClient.SamplePacket());

        Assert.HasCount(1, stranger.TakePackets());
        Assert.HasCount(1, anyone.TakePackets());
    }

    [TestMethod]
    [Timeout(10000)]
    public async Task Receive_UnlistedClientWithoutAcceptAnyPeer_IsDropped()
    {
        await using var tunnel = NewTunnel([], acceptAnyPeer: false);

        await tunnel.ReceivePacketAsync(WireGuardTestKit.Key(9), OtherPacket(ClientAddress), CancellationToken.None);

        Assert.IsFalse(tunnel.Server.AcceptsAnyPeer);
        Assert.IsEmpty(events.Events);
    }

    [TestMethod]
    [Timeout(60000)]
    public async Task Receive_MoreSourcesThanSessionsCanHold_StopsLearningNewOnesButKeepsKnownOnes()
    {
        await using var tunnel = NewTunnel([], acceptAnyPeer: true);
        byte[] key = WireGuardTestKit.Key(9);
        for (int index = 0; index < WireGuardProtocolServer.MaxSessions; index++)
        {
            await tunnel.ReceivePacketAsync(key, OtherPacket(new IPAddress([10, 99, (byte)(index >> 8), (byte)index])), CancellationToken.None);
        }

        await tunnel.ReceivePacketAsync(key, OtherPacket(IPAddress.Parse("10.98.0.1")), CancellationToken.None);
        await tunnel.ReceivePacketAsync(key, OtherPacket(new IPAddress([10, 99, 0, 1])), CancellationToken.None);

        Assert.IsTrue(tunnel.Server.AcceptsAnyPeer);
    }

    private static byte[] OtherPacket(IPAddress source) =>
        Ipv4PacketWriter.Write(new Ipv4Packet(source, IPAddress.Parse("10.77.0.1"), 253, 1, 64, default));

    private WireGuardTunnel NewTunnel(IEnumerable<WireGuardPeer> peers, bool acceptAnyPeer) =>
        new(WireGuardTestKit.Key(7), peers, new FixedWireGuardRandom(5, 6, 7), IPAddress.Parse("10.77.0.1"), clock, new CountingIdentifierRandom(),
            acceptAnyPeer: acceptAnyPeer);
}
