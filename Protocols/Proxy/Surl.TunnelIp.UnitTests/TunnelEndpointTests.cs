using System.Net;

namespace Surl.TunnelIp;

[TestClass]
public sealed class TunnelEndpointTests
{
    private sealed class RecordingSink : ITunnelPacketSink
    {
        internal List<(IPAddress Destination, byte[] Packet)> Sent { get; } = [];

        public void Send(IPAddress destination, ReadOnlyMemory<byte> packet) => Sent.Add((destination, packet.ToArray()));
    }

    private static (TunnelEndpoint Endpoint, RecordingSink Sink) NewEndpoint()
    {
        var sink = new RecordingSink();
        return (new TunnelEndpoint(TunnelTestPackets.Tunnel, sink, new ManualTimeProvider(), new CountingIdentifierRandom()), sink);
    }

    [TestMethod]
    public void Receive_EchoRequest_SendsTheEchoReplyBackToTheSender()
    {
        var (endpoint, sink) = NewEndpoint();

        var result = endpoint.Receive(TunnelTestPackets.EchoRequestPacket());

        Assert.AreEqual(TunnelReceiveOutcome.EchoReplied, result.Outcome);
        Assert.HasCount(1, sink.Sent);
        Assert.AreEqual(TunnelTestPackets.Client, sink.Sent[0].Destination);
        byte[] expected =
        [
            0x45, 0x00, 0x00, 0x1E, // version 4, header 5 words, TOS 0, total length 30
            0x00, 0x01,             // identification 1, the endpoint's first
            0x40, 0x00,             // Don't Fragment
            0x40, 0x01,             // time to live 64, protocol 1, ICMP
            0x26, 0x42,             // header checksum
            0x0A, 0x4D, 0x00, 0x01, // source 10.77.0.1
            0x0A, 0x4D, 0x00, 0x02, // destination 10.77.0.2
            .. TunnelTestPackets.EchoReplyMessage(),
        ];
        CollectionAssert.AreEqual(expected, sink.Sent[0].Packet);
    }

    [TestMethod]
    public void Receive_UdpDatagram_SendsPortUnreachableThatQuotesIt()
    {
        var (endpoint, sink) = NewEndpoint();

        var result = endpoint.Receive(TunnelTestPackets.UdpPacket());

        Assert.AreEqual(TunnelReceiveOutcome.UdpPortUnreachableSent, result.Outcome);
        var sent = sink.Sent.Single().Packet;
        CollectionAssert.AreEqual(new byte[] { 0x45, 0x00, 0x00, 0x38, 0x00, 0x01, 0x40, 0x00, 0x40, 0x01, 0x26, 0x28 }, sent[..12]);
        Assert.AreEqual((byte)0x03, sent[20]);
        Assert.AreEqual((byte)0x03, sent[21]);
        Assert.AreEqual((byte)0x7A, sent[22]);
        Assert.AreEqual((byte)0x1E, sent[23]);
    }

    [TestMethod]
    public void Receive_TwoEchoRequests_GetTwoIdentifications()
    {
        var (endpoint, sink) = NewEndpoint();

        endpoint.Receive(TunnelTestPackets.EchoRequestPacket());
        endpoint.Receive(TunnelTestPackets.EchoRequestPacket());

        Assert.AreEqual((byte)1, sink.Sent[0].Packet[5]);
        Assert.AreEqual((byte)2, sink.Sent[1].Packet[5]);
    }

    [TestMethod]
    public void Receive_BadIpv4Header_IsRejectedWithItsReasonAndSendsNothing()
    {
        var (endpoint, sink) = NewEndpoint();
        var packet = TunnelTestPackets.UdpPacket();
        packet[11] ^= 0x01;

        var result = endpoint.Receive(packet);

        Assert.AreEqual(TunnelReceiveOutcome.Ipv4Rejected, result.Outcome);
        Assert.AreEqual(Ipv4ReadOutcome.BadHeaderChecksum, result.Ipv4Outcome);
        Assert.IsEmpty(sink.Sent);
    }

    [TestMethod]
    public void Receive_PacketForAnotherAddress_IsNotForThisEndpoint()
    {
        var sink = new RecordingSink();
        var endpoint = new TunnelEndpoint(IPAddress.Parse("10.77.0.9"), sink, new ManualTimeProvider(), new CountingIdentifierRandom());

        var result = endpoint.Receive(TunnelTestPackets.EchoRequestPacket());

        Assert.AreEqual(TunnelReceiveOutcome.NotForThisEndpoint, result.Outcome);
        Assert.IsEmpty(sink.Sent);
    }

    [TestMethod]
    public void Receive_EchoWithBadChecksum_IsIgnored()
    {
        var (endpoint, sink) = NewEndpoint();
        var packet = TunnelTestPackets.EchoRequestPacket();
        packet[23] ^= 0x01;

        var result = endpoint.Receive(packet);

        Assert.AreEqual(TunnelReceiveOutcome.IcmpIgnored, result.Outcome);
        Assert.IsEmpty(sink.Sent);
    }

    [TestMethod]
    public void Receive_UdpWithBadChecksum_IsRejected()
    {
        var (endpoint, sink) = NewEndpoint();
        var packet = TunnelTestPackets.UdpPacket();
        packet[27] ^= 0x01;

        var result = endpoint.Receive(packet);

        Assert.AreEqual(TunnelReceiveOutcome.UdpRejected, result.Outcome);
        Assert.IsEmpty(sink.Sent);
    }

    [TestMethod]
    public void Receive_AProtocolItDoesNotSpeak_IsNotSupported()
    {
        var (endpoint, sink) = NewEndpoint();
        var packet = TunnelTestPackets.UdpPacket();
        packet[9] = 47; // GRE

        var result = endpoint.Receive(TunnelTestPackets.WithCorrectHeaderChecksum(packet));

        Assert.AreEqual(TunnelReceiveOutcome.ProtocolNotSupported, result.Outcome);
        Assert.IsEmpty(sink.Sent);
    }

    [TestMethod]
    public void Constructor_RefusesWhatItCannotUse()
    {
        var sink = new RecordingSink();
        var time = new ManualTimeProvider();
        var random = new CountingIdentifierRandom();

        Assert.ThrowsExactly<ArgumentNullException>(() => new TunnelEndpoint(null!, sink, time, random));
        Assert.ThrowsExactly<ArgumentNullException>(() => new TunnelEndpoint(TunnelTestPackets.Tunnel, null!, time, random));
        Assert.ThrowsExactly<ArgumentNullException>(() => new TunnelEndpoint(TunnelTestPackets.Tunnel, sink, null!, random));
        Assert.ThrowsExactly<ArgumentNullException>(() => new TunnelEndpoint(TunnelTestPackets.Tunnel, sink, time, null!));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => new TunnelEndpoint(TunnelTestPackets.Tunnel, sink, time, random, 575));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => new TunnelEndpoint(TunnelTestPackets.Tunnel, sink, time, random, 1501));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => new TunnelEndpoint(TunnelTestPackets.Tunnel, sink, time, random, 1420, new TcpLimits(MaxConnections: 0)));
    }
}
