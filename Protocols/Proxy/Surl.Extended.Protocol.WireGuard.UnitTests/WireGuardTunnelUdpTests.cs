using System.Buffers.Binary;
using System.Net;
using Surl.Protocol.Abstractions;
using Surl.TunnelIp;

namespace Surl.Extended.Protocol.WireGuard;

/// <summary>Datagram servers inside the tunnel (BL-2790): a UDP datagram through the WireGuard session reaches a datagram listener, and the rest gets RFC 792 port unreachable.</summary>
[TestClass]
public sealed class WireGuardTunnelUdpTests
{
    private static readonly IPAddress ClientAddress = IPAddress.Parse("10.77.0.2");
    private static readonly IPAddress TunnelAddress = IPAddress.Parse("10.77.0.1");
    private static readonly byte[] Query = "hello"u8.ToArray();

    private readonly RecordingExchangeLog log = new();
    private readonly RecordingSurlEventPublisher events = new();
    private readonly ManualTimeProvider clock = new();

    [TestMethod]
    [Timeout(10000)]
    public async Task Tunnel_DatagramToAnEchoingServer_ComesBackAndTheFlowsRemoteIsTheClientsInnerEndPoint()
    {
        var (tunnel, client) = Create();
        await using var _t = tunnel;
        await using var listener = await tunnel.Listeners.StartDatagramListenerAsync(new ListenUrl("dns", "10.77.0.1", 5353), CancellationToken.None);
        await client.HandshakeAsync();

        await client.SendIpAsync(UdpPacket(40000, 5353, Query));
        await using var flow = await listener.AcceptFlowAsync(CancellationToken.None);
        await flow.SendAsync(flow.FirstDatagram, CancellationToken.None);

        Assert.AreEqual(new IPEndPoint(ClientAddress, 40000), flow.RemoteEndPoint);
        Assert.AreEqual(new IPEndPoint(TunnelAddress, 5353), flow.LocalEndPoint);
        CollectionAssert.AreEqual(Query, flow.FirstDatagram.ToArray());
        var reply = ParseUdp(client.TakePackets().Single());
        Assert.AreEqual((ushort)5353, reply.SourcePort);
        Assert.AreEqual((ushort)40000, reply.DestinationPort);
        CollectionAssert.AreEqual(Query, reply.Payload.ToArray());
    }

    [TestMethod]
    [Timeout(10000)]
    public async Task Tunnel_FurtherDatagramsFromTheSameClientPort_ReachTheSameFlow()
    {
        var (tunnel, client) = Create();
        await using var _t = tunnel;
        await using var listener = await tunnel.Listeners.StartDatagramListenerAsync(new ListenUrl("tftp", "10.77.0.1", 69), CancellationToken.None);
        await client.HandshakeAsync();

        await client.SendIpAsync(UdpPacket(40000, 69, [1]));
        await using var flow = await listener.AcceptFlowAsync(CancellationToken.None);
        await flow.MoveToNewLocalPortAsync(CancellationToken.None);
        var movedPort = (ushort)((IPEndPoint)flow.LocalEndPoint).Port;
        await client.SendIpAsync(UdpPacket(40000, movedPort, [2]));
        await flow.SendAsync(new byte[] { 3 }, CancellationToken.None);

        CollectionAssert.AreEqual(new byte[] { 2 }, (await flow.ReceiveAsync(CancellationToken.None)).ToArray());
        Assert.AreEqual(movedPort, ParseUdp(client.TakePackets().Single()).SourcePort);
    }

    [TestMethod]
    [Timeout(10000)]
    public async Task Tunnel_DatagramToAnUnservedPort_GetsPortUnreachableWithTheOriginalHeaderAndEightBytes()
    {
        var (tunnel, client) = Create();
        await using var _t = tunnel;
        await client.HandshakeAsync();
        byte[] offending = UdpPacket(40000, 5300, Query);

        await client.SendIpAsync(offending);

        var packet = client.TakePackets().Single();
        var ip = Ipv4PacketReader.Read(packet).Packet!;
        var icmp = ip.Payload.ToArray();
        Assert.AreEqual(Ipv4Protocols.Icmp, ip.Protocol);
        Assert.AreEqual(ClientAddress, ip.Destination);
        Assert.AreEqual((byte)3, icmp[0]);
        Assert.AreEqual((byte)3, icmp[1]);
        Assert.AreEqual(0, InternetChecksum.Compute(icmp));
        CollectionAssert.AreEqual(offending[..28], icmp[8..]);
    }

    [TestMethod]
    [Timeout(10000)]
    public async Task Tunnel_DatagramWithABadUdpChecksum_IsDroppedWithNoFlowAndNoAnswer()
    {
        var (tunnel, client) = Create();
        await using var _t = tunnel;
        await using var listener = await tunnel.Listeners.StartDatagramListenerAsync(new ListenUrl("dns", "10.77.0.1", 5353), CancellationToken.None);
        await client.HandshakeAsync();
        byte[] packet = UdpPacket(40000, 5353, Query);
        packet[Ipv4PacketReader.HeaderLength + 6] ^= 0xFF;

        await client.SendIpAsync(packet);

        Assert.IsEmpty(client.TakePackets());
        using var cancelled = new CancellationTokenSource();
        await cancelled.CancelAsync();
        await Assert.ThrowsAsync<OperationCanceledException>(async () => await listener.AcceptFlowAsync(cancelled.Token));
    }

    [TestMethod]
    [Timeout(10000)]
    public async Task Dispose_EndsEveryDatagramFlow()
    {
        var (tunnel, client) = Create();
        await using var listener = await tunnel.Listeners.StartDatagramListenerAsync(new ListenUrl("dns", "10.77.0.1", 5353), CancellationToken.None);
        await client.HandshakeAsync();
        await client.SendIpAsync(UdpPacket(40000, 5353, Query));
        var flow = await listener.AcceptFlowAsync(CancellationToken.None);
        var pendingRead = flow.ReceiveAsync(CancellationToken.None).AsTask();

        await tunnel.DisposeAsync();

        await Assert.ThrowsExactlyAsync<ObjectDisposedException>(async () => await pendingRead);
        await Assert.ThrowsExactlyAsync<ObjectDisposedException>(async () => await flow.SendAsync(Query, CancellationToken.None));
        await flow.DisposeAsync();
    }

    private (WireGuardTunnel Tunnel, TunnelClient Client) Create()
    {
        var tunnel = new WireGuardTunnel(
            WireGuardTestKit.Key(7),
            [new WireGuardPeer(WireGuardTestKit.Initiator(1, WireGuardTestKit.Key(9)).StaticPublicKey, null, ClientAddress)],
            new FixedWireGuardRandom(5, 6, 7),
            TunnelAddress,
            clock,
            new CountingIdentifierRandom());

        return (tunnel, new TunnelClient(tunnel, 1, ClientAddress, clock, log, events));
    }

    private static byte[] UdpPacket(ushort sourcePort, ushort destinationPort, byte[] payload) =>
        Ipv4PacketWriter.Write(new Ipv4Packet(
            ClientAddress,
            TunnelAddress,
            Ipv4Protocols.Udp,
            1,
            64,
            UdpDatagramWriter.Write(new UdpDatagram(sourcePort, destinationPort, payload), ClientAddress, TunnelAddress)));

    /// <summary>Reads a UDP datagram from a packet the peer sent, verifying the IPv4 header and the UDP checksum with the library's readers.</summary>
    private static UdpDatagram ParseUdp(byte[] packet)
    {
        var ip = Ipv4PacketReader.Read(packet).Packet!;
        Assert.AreEqual(Ipv4Protocols.Udp, ip.Protocol);

        return UdpDatagramReader.Read(ip.Payload.Span, ip.Source, ip.Destination).Datagram!;
    }
}
