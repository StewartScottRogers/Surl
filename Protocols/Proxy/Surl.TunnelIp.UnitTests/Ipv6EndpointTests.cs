using System.Buffers.Binary;
using System.Net;
using System.Text;

namespace Surl.TunnelIp;

[TestClass]
public sealed class Ipv6EndpointTests
{
    private const uint ClientIsn = 1000;
    private const uint ServerIsn = 0x1000;

    [TestMethod]
    public async Task Receive_SynToAListenedPort_GetsSynAckWithTheRightPseudoHeaderChecksum()
    {
        var harness = new Ipv6Harness();
        await using var listener = harness.Endpoint.ListenTcp(80);

        var outcome = harness.SendTcp(TcpFlags.Syn, ClientIsn, 0, null, 1440);

        Assert.AreEqual(TunnelReceiveOutcome.TcpSynAckSent, outcome);
        var packet = harness.TakePackets().Single();
        Assert.AreEqual(40 + 24, packet.Length);
        CollectionAssert.AreEqual(Ipv6Wire.Tunnel.GetAddressBytes(), packet[8..24]);
        CollectionAssert.AreEqual(Ipv6Wire.Client.GetAddressBytes(), packet[24..40]);
        var synAck = Ipv6Wire.DecodeTcp(packet);
        Assert.IsTrue(synAck.ChecksumsValid);
        Assert.AreEqual(TcpFlags.Syn | TcpFlags.Ack, synAck.Flags);
        Assert.AreEqual(ClientIsn + 1, synAck.Acknowledgement);
        Assert.AreEqual(ServerIsn, synAck.Sequence);
        Assert.AreEqual((ushort)1360, synAck.MaxSegmentSize); // MTU 1420 less 40 of IPv6 and 20 of TCP
    }

    [TestMethod]
    public void Receive_SynToAnUnlistenedPort_GetsAResetWithAValidChecksum()
    {
        var harness = new Ipv6Harness();

        var outcome = harness.SendTcp(TcpFlags.Syn, ClientIsn, 0);

        Assert.AreEqual(TunnelReceiveOutcome.TcpResetSent, outcome);
        var reset = harness.TakeSegments().Single();
        Assert.IsTrue(reset.ChecksumsValid);
        Assert.AreEqual(TcpFlags.Rst | TcpFlags.Ack, reset.Flags);
    }

    [TestMethod]
    [Timeout(10000)]
    public async Task Receive_AnHttpShapedExchange_CompletesOverIpv6()
    {
        var harness = new Ipv6Harness();
        await using var listener = harness.Endpoint.ListenTcp(80);
        harness.SendTcp(TcpFlags.Syn, ClientIsn, 0, null, 1440);
        var synAck = harness.TakeSegments().Single();
        harness.SendTcp(TcpFlags.Ack, ClientIsn + 1, synAck.Sequence + 1);
        var connection = await listener.AcceptAsync(CancellationToken.None);
        var request = Encoding.ASCII.GetBytes("GET / HTTP/1.1\r\nHost: [2001:db8::1]\r\n\r\n");
        var response = Encoding.ASCII.GetBytes("HTTP/1.1 200 OK\r\nContent-Length: 2\r\n\r\nhi");

        harness.SendTcp(TcpFlags.Ack, ClientIsn + 1, synAck.Sequence + 1, request);
        var requestAck = harness.TakeSegments().Single();
        var buffer = new byte[256];
        var read = await connection.ReadAsync(buffer, CancellationToken.None);
        await connection.WriteAsync(response, CancellationToken.None);
        var data = harness.TakeSegments().Single();
        harness.SendTcp(TcpFlags.Ack, ClientIsn + 1 + (uint)request.Length, data.Sequence + (uint)response.Length);
        harness.SendTcp(TcpFlags.Fin | TcpFlags.Ack, ClientIsn + 1 + (uint)request.Length, data.Sequence + (uint)response.Length);
        var finAck = harness.TakeSegments();

        Assert.IsTrue(requestAck.ChecksumsValid);
        Assert.AreEqual(ClientIsn + 1 + (uint)request.Length, requestAck.Acknowledgement);
        CollectionAssert.AreEqual(request, buffer[..read]);
        Assert.IsTrue(data.ChecksumsValid);
        CollectionAssert.AreEqual(response, data.Payload);
        Assert.IsTrue(finAck.TrueForAll(segment => segment.ChecksumsValid));
        Assert.IsTrue(finAck.Exists(segment => segment.Acknowledgement == ClientIsn + 2 + (uint)request.Length));
    }

    [TestMethod]
    public void Receive_TcpWithAChangedByte_IsABadChecksum()
    {
        var harness = new Ipv6Harness();
        var packet = Ipv6Wire.TcpPacket(TcpFlags.Syn, ClientIsn, 0);
        packet[^1] ^= 0x01;

        Assert.AreEqual(TunnelReceiveOutcome.TcpBadChecksum, harness.Endpoint.Receive(packet).Outcome);
        Assert.IsEmpty(harness.TakePackets());
    }

    [TestMethod]
    public void Receive_TcpTooShort_IsMalformed()
    {
        var harness = new Ipv6Harness();

        var result = harness.Endpoint.Receive(Ipv6Wire.Packet(Ipv6Wire.Client, Ipv6Wire.Tunnel, 6, new byte[10]));

        Assert.AreEqual(TunnelReceiveOutcome.TcpSegmentMalformed, result.Outcome);
    }

    [TestMethod]
    public void Receive_EchoRequest_GetsAnEchoReplyWithAValidChecksum()
    {
        var harness = new Ipv6Harness();

        var result = harness.Endpoint.Receive(Ipv6Wire.EchoRequestPacket());

        Assert.AreEqual(TunnelReceiveOutcome.EchoReplied, result.Outcome);
        var packet = harness.TakePackets().Single();
        CollectionAssert.AreEqual(new byte[] { 0x60, 0x00, 0x00, 0x00, 0x00, 0x0A, 58, 64 }, packet[..8]);
        CollectionAssert.AreEqual(Ipv6Wire.Tunnel.GetAddressBytes(), packet[8..24]);
        CollectionAssert.AreEqual(Ipv6Wire.Client.GetAddressBytes(), packet[24..40]);
        var reply = packet[40..];
        CollectionAssert.AreEqual(new byte[] { 129, 0 }, reply[..2]);
        CollectionAssert.AreEqual(new byte[] { 0x00, 0x01, 0x00, 0x02, 0x61, 0x62 }, reply[4..]);
        Assert.AreEqual((ushort)0, Ipv6Wire.PseudoChecksum(Ipv6Wire.Tunnel, Ipv6Wire.Client, 58, reply));
    }

    [TestMethod]
    public void Receive_EchoWithAWrongChecksum_IsIgnored()
    {
        var harness = new Ipv6Harness();
        var packet = Ipv6Wire.EchoRequestPacket();
        packet[43] ^= 0x01;

        Assert.AreEqual(TunnelReceiveOutcome.IcmpIgnored, harness.Endpoint.Receive(packet).Outcome);
        Assert.IsEmpty(harness.TakePackets());
    }

    [TestMethod]
    public void Receive_EchoChecksummedAsIpv4WouldBe_IsIgnored()
    {
        var harness = new Ipv6Harness();
        byte[] message = [128, 0, 0, 0, 0, 1, 0, 2, 0x61, 0x62];
        BinaryPrimitives.WriteUInt16BigEndian(message.AsSpan(2), TcpWire.Checksum(message));

        var result = harness.Endpoint.Receive(Ipv6Wire.Packet(Ipv6Wire.Client, Ipv6Wire.Tunnel, 58, message));

        Assert.AreEqual(TunnelReceiveOutcome.IcmpIgnored, result.Outcome);
    }

    [TestMethod]
    public void Receive_TruncatedIcmpv6_IsIgnored()
    {
        var harness = new Ipv6Harness();

        var result = harness.Endpoint.Receive(Ipv6Wire.Packet(Ipv6Wire.Client, Ipv6Wire.Tunnel, 58, new byte[4]));

        Assert.AreEqual(TunnelReceiveOutcome.IcmpIgnored, result.Outcome);
    }

    [TestMethod]
    public void Receive_AnEchoReplyOrAnEchoRequestWithACode_IsIgnored()
    {
        var harness = new Ipv6Harness();

        var reply = harness.Endpoint.Receive(Ipv6Wire.Packet(Ipv6Wire.Client, Ipv6Wire.Tunnel, 58, Ipv6Wire.IcmpMessage(129)));
        var coded = harness.Endpoint.Receive(Ipv6Wire.Packet(Ipv6Wire.Client, Ipv6Wire.Tunnel, 58, Ipv6Wire.IcmpMessage(128, 1)));

        Assert.AreEqual(TunnelReceiveOutcome.IcmpIgnored, reply.Outcome);
        Assert.AreEqual(TunnelReceiveOutcome.IcmpIgnored, coded.Outcome);
        Assert.IsEmpty(harness.TakePackets());
    }

    [TestMethod]
    public void Receive_UdpToAPortNobodyServes_GetsPortUnreachableThatQuotesIt()
    {
        var harness = new Ipv6Harness();
        var offending = Ipv6Wire.UdpPacket();

        var result = harness.Endpoint.Receive(offending);

        Assert.AreEqual(TunnelReceiveOutcome.UdpPortUnreachableSent, result.Outcome);
        var packet = harness.TakePackets().Single();
        Assert.AreEqual((byte)58, packet[6]);
        var message = packet[40..];
        CollectionAssert.AreEqual(new byte[] { 1, 4 }, message[..2]); // destination unreachable, port unreachable (RFC 4443 section 3.1)
        CollectionAssert.AreEqual(new byte[] { 0, 0, 0, 0 }, message[4..8]);
        CollectionAssert.AreEqual(offending, message[8..]);
        Assert.AreEqual((ushort)0, Ipv6Wire.PseudoChecksum(Ipv6Wire.Tunnel, Ipv6Wire.Client, 58, message));
    }

    [TestMethod]
    public void Receive_UdpWithALongPayload_QuotesOnlyWhatKeepsTheErrorWithin1280Bytes()
    {
        var harness = new Ipv6Harness();
        var datagram = new byte[1400];
        BinaryPrimitives.WriteUInt16BigEndian(datagram.AsSpan(4), (ushort)datagram.Length);
        BinaryPrimitives.WriteUInt16BigEndian(datagram.AsSpan(6), Ipv6Wire.PseudoChecksum(Ipv6Wire.Client, Ipv6Wire.Tunnel, 17, datagram));

        harness.Endpoint.Receive(Ipv6Wire.Packet(Ipv6Wire.Client, Ipv6Wire.Tunnel, 17, datagram));

        Assert.AreEqual(1280, harness.TakePackets().Single().Length);
    }

    [TestMethod]
    public void Receive_UdpWithoutAChecksum_IsRejectedBecauseIpv6RequiresOne()
    {
        var harness = new Ipv6Harness();

        var result = harness.Endpoint.Receive(Ipv6Wire.UdpPacket(withChecksum: false));

        Assert.AreEqual(TunnelReceiveOutcome.UdpRejected, result.Outcome);
        Assert.IsEmpty(harness.TakePackets());
    }

    [TestMethod]
    public void Receive_UdpWithAWrongChecksum_IsRejected()
    {
        var harness = new Ipv6Harness();
        var packet = Ipv6Wire.UdpPacket();
        packet[^1] ^= 0x01;

        Assert.AreEqual(TunnelReceiveOutcome.UdpRejected, harness.Endpoint.Receive(packet).Outcome);
    }

    [TestMethod]
    public void Receive_FragmentHeader_IsRejectedByName()
    {
        var harness = new Ipv6Harness();
        byte[] fragmentHeader = [6, 0, 0, 0, 0, 0, 0, 1];

        var result = harness.Endpoint.Receive(Ipv6Wire.Packet(Ipv6Wire.Client, Ipv6Wire.Tunnel, 44, fragmentHeader));

        Assert.AreEqual(TunnelReceiveOutcome.Ipv6Rejected, result.Outcome);
        Assert.AreEqual(Ipv6ReadOutcome.FragmentHeader, result.Ipv6Outcome);
        Assert.IsEmpty(harness.TakePackets());
    }

    [TestMethod]
    [DataRow((byte)0)]
    [DataRow((byte)43)]
    [DataRow((byte)51)]
    [DataRow((byte)60)]
    public void Receive_AnExtensionHeader_IsRejectedByName(byte nextHeader)
    {
        var harness = new Ipv6Harness();

        var result = harness.Endpoint.Receive(Ipv6Wire.Packet(Ipv6Wire.Client, Ipv6Wire.Tunnel, nextHeader, new byte[8]));

        Assert.AreEqual(TunnelReceiveOutcome.Ipv6Rejected, result.Outcome);
        Assert.AreEqual(Ipv6ReadOutcome.ExtensionHeaderNotSupported, result.Ipv6Outcome);
    }

    [TestMethod]
    public void Receive_ANextHeaderItDoesNotSpeak_IsNotSupported()
    {
        var harness = new Ipv6Harness();

        var result = harness.Endpoint.Receive(Ipv6Wire.Packet(Ipv6Wire.Client, Ipv6Wire.Tunnel, 59, new byte[8]));

        Assert.AreEqual(TunnelReceiveOutcome.ProtocolNotSupported, result.Outcome);
    }

    [TestMethod]
    public void Receive_PacketForAnotherAddressOrAnIpv4Packet_IsNotForThisEndpoint()
    {
        var harness = new Ipv6Harness();

        var other = harness.Endpoint.Receive(Ipv6Wire.Packet(Ipv6Wire.Client, IPAddress.Parse("2001:db8::9"), 58, Ipv6Wire.IcmpMessage(128)));
        var ipv4 = harness.Endpoint.Receive(TunnelTestPackets.EchoRequestPacket());

        Assert.AreEqual(TunnelReceiveOutcome.NotForThisEndpoint, other.Outcome);
        Assert.AreEqual(TunnelReceiveOutcome.NotForThisEndpoint, ipv4.Outcome);
        Assert.IsEmpty(harness.TakePackets());
    }

    [TestMethod]
    public void Receive_NothingAtAll_IsAnIpv4Truncation()
    {
        var harness = new Ipv6Harness();

        var result = harness.Endpoint.Receive([]);

        Assert.AreEqual(TunnelReceiveOutcome.Ipv4Rejected, result.Outcome);
        Assert.AreEqual(Ipv4ReadOutcome.Truncated, result.Ipv4Outcome);
    }

    [TestMethod]
    public void Receive_TruncatedIpv6Header_IsRejected()
    {
        var harness = new Ipv6Harness();

        var result = harness.Endpoint.Receive(Ipv6Wire.EchoRequestPacket().AsSpan(0, 39));

        Assert.AreEqual(Ipv6ReadOutcome.Truncated, result.Ipv6Outcome);
    }

    [TestMethod]
    public async Task Constructor_OverIpv6_NeedsAnMtuOfAtLeast1280AndOffersMssLessThan60()
    {
        var time = new ManualTimeProvider();
        var random = new CountingIdentifierRandom();

        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => new TunnelEndpoint(Ipv6Wire.Tunnel, new NullSink(), time, random, 1279));
        var minimum = new Ipv6Harness(1280);
        await using var listener = minimum.Endpoint.ListenTcp(80);
        minimum.SendTcp(TcpFlags.Syn, ClientIsn, 0, null, 1440);
        Assert.AreEqual((ushort)1220, minimum.TakeSegments().Single().MaxSegmentSize);
    }

    private sealed class NullSink : ITunnelPacketSink
    {
        public void Send(IPAddress destination, ReadOnlyMemory<byte> packet)
        {
        }
    }
}
