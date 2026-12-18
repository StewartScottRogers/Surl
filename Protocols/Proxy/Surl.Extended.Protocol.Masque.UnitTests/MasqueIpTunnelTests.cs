using System.Net;
using Surl.Http3;
using Surl.Protocol.Abstractions;

namespace Surl.Extended.Protocol.Masque;

/// <summary>The CONNECT-IP relay of RFC 9484 sections 4.7 and 6 with no QUIC: the setup capsules, the UDP gateway, ICMP, the drops and the ends.</summary>
[TestClass]
public sealed class MasqueIpTunnelTests
{
    public TestContext TestContext { get; set; } = null!;

    private CancellationToken Token => TestContext.CancellationToken;

    [TestMethod]
    public async Task RunAsync_Start_WritesAddressAssignThenRouteAdvertisementOfTheAllowedRanges()
    {
        await using var run = RunningTunnel.Start(Token);

        await run.UntilAsync(() => run.Stream.WrittenCapsules.Count == 2);

        Assert.AreEqual(MasqueIpCapsules.AddressAssignType, run.Stream.WrittenCapsules[0].Type);
        Assert.AreEqual("00" + "04" + "0A4E0002" + "20", Convert.ToHexString(run.Stream.WrittenCapsules[0].Value), "Request ID 0, IPv4, 10.78.0.2, prefix 32.");
        Assert.AreEqual(MasqueIpCapsules.RouteAdvertisementType, run.Stream.WrittenCapsules[1].Type);
        Assert.AreEqual("04" + "7F000000" + "7FFFFFFF" + "00", Convert.ToHexString(run.Stream.WrittenCapsules[1].Value), "IPv4, 127.0.0.0 to 127.255.255.255, any protocol.");
    }

    [TestMethod]
    public async Task RunAsync_ScopedToATargetAndProtocol_AdvertisesThatOneAddressAndProtocol()
    {
        await using var run = RunningTunnel.Start(Token, target: "127.0.0.5", ipProtocol: 17);

        await run.UntilAsync(() => run.Stream.WrittenCapsules.Count == 2);

        Assert.AreEqual("04" + "7F000005" + "7F000005" + "11", Convert.ToHexString(run.Stream.WrittenCapsules[1].Value));
    }

    [TestMethod]
    public async Task RunAsync_AddressRequests_AreAnsweredPerRequestId()
    {
        await using var run = RunningTunnel.Start(Token);
        await run.UntilAsync(() => run.Stream.WrittenCapsules.Count == 2);

        run.Stream.QueueCapsule(
            MasqueIpCapsules.AddressRequestType,
            Convert.FromHexString(
                "01" + "04" + "00000000" + "20"
                + "02" + "04" + "00000000" + "20"
                + "03" + "04" + "0A090909" + "20"
                + "04" + "06" + "00000000000000000000000000000000" + "80"));
        await run.UntilAsync(() => run.Stream.WrittenCapsules.Count == 3);

        Assert.AreEqual(MasqueIpCapsules.AddressAssignType, run.Stream.WrittenCapsules[2].Type);
        Assert.AreEqual(
            "01" + "04" + "0A4E0002" + "20" + "02" + "04" + "00000000" + "20" + "03" + "04" + "00000000" + "20" + "04" + "06" + "00000000000000000000000000000000" + "80",
            Convert.ToHexString(run.Stream.WrittenCapsules[2].Value),
            "The first request is granted the one address, the rest are rejected with an all-zero address and the full prefix.");
        Assert.IsFalse(run.Tunnel.IsAborted);
    }

    [TestMethod]
    public async Task RunAsync_AddressRequestForTheAssignedAddress_IsGranted()
    {
        await using var run = RunningTunnel.Start(Token);
        await run.UntilAsync(() => run.Stream.WrittenCapsules.Count == 2);

        run.Stream.QueueCapsule(MasqueIpCapsules.AddressRequestType, Convert.FromHexString("07" + "04" + "0A4E0002" + "20"));
        await run.UntilAsync(() => run.Stream.WrittenCapsules.Count == 3);

        Assert.AreEqual("07" + "04" + "0A4E0002" + "20", Convert.ToHexString(run.Stream.WrittenCapsules[2].Value));
    }

    [TestMethod]
    [DataRow("", DisplayName = "No requested address (RFC 9484 section 4.7.2)")]
    [DataRow("00" + "04" + "00000000" + "20", DisplayName = "Request ID zero")]
    [DataRow("01", DisplayName = "Cut short after the request ID")]
    [DataRow("01" + "05" + "00000000" + "20", DisplayName = "IP version 5")]
    [DataRow("01" + "04" + "000000", DisplayName = "An address cut short")]
    [DataRow("01" + "04" + "00000000" + "21", DisplayName = "A prefix past 32")]
    [DataRow("01" + "06" + "00000000000000000000000000000000" + "81", DisplayName = "A prefix past 128")]
    public async Task RunAsync_MalformedAddressRequest_AbortsTheTunnel(string valueHex)
    {
        await using var run = RunningTunnel.Start(Token);

        run.Stream.QueueCapsule(MasqueIpCapsules.AddressRequestType, Convert.FromHexString(valueHex));

        await run.Running.WaitAsync(TimeSpan.FromSeconds(30), Token);
        Assert.IsTrue(run.Tunnel.IsAborted);
    }

    [TestMethod]
    public async Task RunAsync_UdpPacket_ReachesTheTargetAndTheReplyReturnsAsAnIpv4UdpPacket()
    {
        await using var run = RunningTunnel.Start(Token);

        run.Stream.QueueDatagram(UnitTestIpPackets.InDatagram(UnitTestIpPackets.UdpPacket(40000, 5353, [1, 2, 3])));
        await run.UntilAsync(() => run.Origin.Flows.Count == 1 && run.Origin.Flows[0].SentDatagrams.Count == 1);
        run.Origin.Flows[0].DeliverFromOrigin(new byte[] { 9, 8, 7, 6, 5 });
        await run.UntilAsync(() => run.Stream.Sent.Count == 1);

        Assert.AreEqual("127.0.0.1", run.Origin.Requests.Single().Host);
        Assert.AreEqual(5353, run.Origin.Requests.Single().Port);
        CollectionAssert.AreEqual(new byte[] { 1, 2, 3 }, run.Origin.Flows[0].SentDatagrams[0]);
        var reply = UnitTestIpPackets.Parse(run.Stream.Sent[0]);
        Assert.AreEqual("127.0.0.1", reply.Source);
        Assert.AreEqual(UnitTestIpPackets.Client, reply.Destination);
        var (sourcePort, destinationPort, payload) = UnitTestIpPackets.ParseUdp(reply);
        Assert.AreEqual(5353, sourcePort);
        Assert.AreEqual(40000, destinationPort);
        CollectionAssert.AreEqual(new byte[] { 9, 8, 7, 6, 5 }, payload);
        Assert.AreEqual(1, run.Tunnel.DatagramsFromClient);
        Assert.AreEqual(1, run.Tunnel.DatagramsToClient);
        Assert.AreEqual(UnitTestIpPackets.UdpPacket(40000, 5353, [1, 2, 3]).Length, run.Tunnel.BytesFromClient);
        Assert.AreEqual(run.Stream.Sent[0].Length - 1, run.Tunnel.BytesToClient);
    }

    [TestMethod]
    public async Task RunAsync_UdpPacketInADatagramCapsule_ReachesTheTarget()
    {
        await using var run = RunningTunnel.Start(Token);

        run.Stream.QueueCapsule(Http3Capsule.DatagramType, UnitTestIpPackets.InDatagram(UnitTestIpPackets.UdpPacket(40000, 5353, [1])));

        await run.UntilAsync(() => run.Origin.Flows.Count == 1 && run.Origin.Flows[0].SentDatagrams.Count == 1);
    }

    [TestMethod]
    public async Task RunAsync_SameFlowTwice_ReusesTheFlowAndAnotherSourcePortOpensAnother()
    {
        await using var run = RunningTunnel.Start(Token);

        run.Stream.QueueDatagram(UnitTestIpPackets.InDatagram(UnitTestIpPackets.UdpPacket(40000, 5353, [1])));
        run.Stream.QueueDatagram(UnitTestIpPackets.InDatagram(UnitTestIpPackets.UdpPacket(40000, 5353, [2])));
        run.Stream.QueueDatagram(UnitTestIpPackets.InDatagram(UnitTestIpPackets.UdpPacket(40001, 5353, [3])));
        await run.UntilAsync(() => run.Origin.Flows.Sum(flow => flow.SentDatagrams.Count) == 3);

        Assert.HasCount(2, run.Origin.Flows);
    }

    [TestMethod]
    public async Task RunAsync_SixtyFourFlowsAreServedAndTheSixtyFifthGetsCode13()
    {
        await using var run = RunningTunnel.Start(Token);

        for (ushort port = 1; port <= MasqueIpTunnel.MaximumFlows + 1; port++)
        {
            run.Stream.QueueDatagram(UnitTestIpPackets.InDatagram(UnitTestIpPackets.UdpPacket((ushort)(40000 + port), 5353, [1])));
        }

        await run.UntilAsync(() => run.Stream.Sent.Count == 1);

        Assert.HasCount(MasqueIpTunnel.MaximumFlows, run.Origin.Flows);
        var error = UnitTestIpPackets.Parse(run.Stream.Sent[0]);
        Assert.AreEqual(UnitTestIpPackets.Proxy, error.Source);
        Assert.AreEqual(3, error.IcmpType);
        Assert.AreEqual(13, error.IcmpCode);
    }

    [TestMethod]
    [DataRow(OriginConnectionFailure.NotAllowed, 13)]
    [DataRow(OriginConnectionFailure.Unreachable, 1)]
    [DataRow(OriginConnectionFailure.TimedOut, 1)]
    public async Task RunAsync_UdpToADestinationTheSeamRefuses_GetsDestinationUnreachable(OriginConnectionFailure failure, int code)
    {
        await using var run = RunningTunnel.Start(Token);
        run.Origin.Refuse("127.0.0.1", 53, failure);

        run.Stream.QueueDatagram(UnitTestIpPackets.InDatagram(UnitTestIpPackets.UdpPacket(40000, 53, [1])));
        await run.UntilAsync(() => run.Stream.Sent.Count == 1);

        var error = UnitTestIpPackets.Parse(run.Stream.Sent[0]);
        Assert.AreEqual(1, error.Protocol);
        Assert.AreEqual(3, error.IcmpType);
        Assert.AreEqual(code, error.IcmpCode);
        Assert.AreEqual(0, UnitTestIpPackets.Checksum(error.Payload), "The ICMP checksum holds.");
        var offending = UnitTestIpPackets.UdpPacket(40000, 53, [1]);
        CollectionAssert.AreEqual(offending[..28], error.Payload[8..], "RFC 792: the offending header and its first 8 bytes.");
    }

    [TestMethod]
    public async Task RunAsync_IdleFlow_IsClosedAfter120SecondsAndAnActiveOneStays()
    {
        var clock = new UnitTestTimerRecordingClock();
        await using var run = RunningTunnel.Start(Token, clock: clock);
        run.Stream.QueueDatagram(UnitTestIpPackets.InDatagram(UnitTestIpPackets.UdpPacket(40000, 5353, [1])));
        await run.UntilAsync(() => run.Origin.Flows.Count == 1 && run.Origin.Flows[0].SentDatagrams.Count == 1 && clock.HasTimerSetFor(MasqueIpTunnel.FlowIdleTimeout));
        clock.Advance(TimeSpan.FromSeconds(60));
        run.Stream.QueueDatagram(UnitTestIpPackets.InDatagram(UnitTestIpPackets.UdpPacket(40001, 5353, [2])));
        await run.UntilAsync(() => run.Origin.Flows.Count == 2 && run.Origin.Flows[1].SentDatagrams.Count == 1);

        clock.Advance(TimeSpan.FromSeconds(60));
        await run.UntilAsync(() => run.Origin.Flows[0].Disposed);

        Assert.IsFalse(run.Origin.Flows[1].Disposed);
        run.Stream.QueueDatagram(UnitTestIpPackets.InDatagram(UnitTestIpPackets.UdpPacket(40000, 5353, [3])));
        await run.UntilAsync(() => run.Origin.Flows.Count == 3);
    }

    [TestMethod]
    public async Task RunAsync_FlowThatFailsToReceive_ClosesAloneAndTheTunnelGoesOn()
    {
        var connector = new UnitTestFaultyReceiveUdpOriginConnector();
        await using var run = RunningTunnel.Start(Token, connector: connector);

        run.Stream.QueueDatagram(UnitTestIpPackets.InDatagram(UnitTestIpPackets.UdpPacket(40000, 5353, [1])));
        await run.UntilAsync(() => connector.Opened == 1 && run.Log.Entries.Count > 0);
        run.Stream.QueueDatagram(UnitTestIpPackets.InDatagram(UnitTestIpPackets.UdpPacket(40000, 5353, [2])));

        await run.UntilAsync(() => connector.Opened == 2);
        Assert.IsFalse(run.Running.IsCompleted);
    }

    [TestMethod]
    public async Task RunAsync_AddressRequestsThatAreFirstIpv6OrForAnotherAddress_AreRejectedAndALaterOneGranted()
    {
        await using var run = RunningTunnel.Start(Token);
        await run.UntilAsync(() => run.Stream.WrittenCapsules.Count == 2);

        run.Stream.QueueCapsule(MasqueIpCapsules.AddressRequestType, Convert.FromHexString("01" + "06" + "00000000000000000000000000000000" + "80" + "02" + "04" + "0A090909" + "20" + "03" + "04" + "00000000" + "20"));
        await run.UntilAsync(() => run.Stream.WrittenCapsules.Count == 3);

        Assert.AreEqual(
            "01" + "06" + "00000000000000000000000000000000" + "80" + "02" + "04" + "00000000" + "20" + "03" + "04" + "0A4E0002" + "20",
            Convert.ToHexString(run.Stream.WrittenCapsules[2].Value));
    }

    [TestMethod]
    public async Task RunAsync_SendToAFlowFails_EndsTheTunnelAndNotesIt()
    {
        var connector = new UnitTestThrowingUdpOriginConnector(finishesDisposingLater: true);
        await using var run = RunningTunnel.Start(Token, connector: connector);

        run.Stream.QueueDatagram(UnitTestIpPackets.InDatagram(UnitTestIpPackets.UdpPacket(40000, 5353, [1])));

        await run.Running.WaitAsync(TimeSpan.FromSeconds(30), Token);
        Assert.IsTrue(connector.Disposed);
        Assert.IsTrue(run.Log.Entries.Count > 0);
    }

    [TestMethod]
    public async Task RunAsync_ReplyThatCannotBeSent_IsNotCounted()
    {
        await using var run = RunningTunnel.Start(Token);
        run.Stream.Accepts = false;

        run.Stream.QueueDatagram(UnitTestIpPackets.InDatagram(UnitTestIpPackets.UdpPacket(40000, 5353, [1])));
        await run.UntilAsync(() => run.Origin.Flows.Count == 1 && run.Origin.Flows[0].SentDatagrams.Count == 1);
        run.Origin.Flows[0].DeliverFromOrigin(new byte[] { 1 });
        await run.UntilAsync(() => run.Stream.Attempts == 1);

        Assert.AreEqual(0, run.Tunnel.DatagramsToClient);
        Assert.AreEqual(0, run.Tunnel.BytesToClient);
    }

    [TestMethod]
    public async Task RunAsync_EchoRequestToTheTunnelAddress_GetsAnEchoReply()
    {
        await using var run = RunningTunnel.Start(Token);
        var request = UnitTestIpPackets.EchoRequest([0xAA, 0xBB]);

        run.Stream.QueueDatagram(UnitTestIpPackets.InDatagram(UnitTestIpPackets.Ipv4(1, UnitTestIpPackets.Client, UnitTestIpPackets.Proxy, request)));
        await run.UntilAsync(() => run.Stream.Sent.Count == 1);

        var reply = UnitTestIpPackets.Parse(run.Stream.Sent[0]);
        Assert.AreEqual(UnitTestIpPackets.Proxy, reply.Source);
        Assert.AreEqual(UnitTestIpPackets.Client, reply.Destination);
        Assert.AreEqual(1, reply.Protocol);
        Assert.AreEqual(0, reply.IcmpType, "Echo reply.");
        Assert.AreEqual("0102" + "0003" + "AABB", Convert.ToHexString(reply.Payload[4..]), "The identifier, sequence number and data come back.");
        Assert.AreEqual(0, UnitTestIpPackets.Checksum(reply.Payload));
    }

    [TestMethod]
    public async Task RunAsync_EchoRequestToTheTunnelAddress_IsAnsweredWhateverTheScopedProtocol()
    {
        await using var run = RunningTunnel.Start(Token, ipProtocol: 17);

        run.Stream.QueueDatagram(UnitTestIpPackets.InDatagram(UnitTestIpPackets.Ipv4(1, UnitTestIpPackets.Client, UnitTestIpPackets.Proxy, UnitTestIpPackets.EchoRequest([]))));

        await run.UntilAsync(() => run.Stream.Sent.Count == 1);
    }

    [TestMethod]
    [DataRow(17, 3, DisplayName = "UDP to the proxy: port unreachable")]
    [DataRow(6, 13, DisplayName = "TCP to the proxy: administratively prohibited")]
    [DataRow(47, 2, DisplayName = "Another protocol to the proxy: protocol unreachable")]
    public async Task RunAsync_NonIcmpToTheTunnelAddress_GetsDestinationUnreachable(int protocol, int code)
    {
        await using var run = RunningTunnel.Start(Token);

        run.Stream.QueueDatagram(UnitTestIpPackets.InDatagram(UnitTestIpPackets.Ipv4((byte)protocol, UnitTestIpPackets.Client, UnitTestIpPackets.Proxy, new byte[12])));
        await run.UntilAsync(() => run.Stream.Sent.Count == 1);

        var error = UnitTestIpPackets.Parse(run.Stream.Sent[0]);
        Assert.AreEqual(3, error.IcmpType);
        Assert.AreEqual(code, error.IcmpCode);
    }

    [TestMethod]
    [DataRow(1, DisplayName = "TTL 1")]
    [DataRow(0, DisplayName = "TTL 0")]
    public async Task RunAsync_UdpPacketWithAnExpiredTimeToLive_GetsTimeExceeded(int ttl)
    {
        await using var run = RunningTunnel.Start(Token);

        run.Stream.QueueDatagram(UnitTestIpPackets.InDatagram(UnitTestIpPackets.UdpPacket(40000, 5353, [1], ttl: (byte)ttl)));
        await run.UntilAsync(() => run.Stream.Sent.Count == 1);

        var error = UnitTestIpPackets.Parse(run.Stream.Sent[0]);
        Assert.AreEqual(11, error.IcmpType);
        Assert.AreEqual(0, error.IcmpCode);
        Assert.AreEqual(UnitTestIpPackets.Proxy, error.Source);
        Assert.IsEmpty(run.Origin.Requests, "Nothing is relayed.");
    }

    [TestMethod]
    [DataRow(6, 13, DisplayName = "TCP: administratively prohibited")]
    [DataRow(47, 2, DisplayName = "Another protocol: protocol unreachable")]
    public async Task RunAsync_TcpOrAnotherProtocolToARelayedAddress_GetsDestinationUnreachable(int protocol, int code)
    {
        await using var run = RunningTunnel.Start(Token);

        run.Stream.QueueDatagram(UnitTestIpPackets.InDatagram(UnitTestIpPackets.Ipv4((byte)protocol, UnitTestIpPackets.Client, "127.0.0.1", new byte[20])));
        await run.UntilAsync(() => run.Stream.Sent.Count == 1);

        var error = UnitTestIpPackets.Parse(run.Stream.Sent[0]);
        Assert.AreEqual(3, error.IcmpType);
        Assert.AreEqual(code, error.IcmpCode);
    }

    [TestMethod]
    public async Task RunAsync_UdpToAnAddressOutsideTheRoutes_GetsCode13()
    {
        await using var run = RunningTunnel.Start(Token);
        run.Stream.YieldsBeforeSending = true;

        run.Stream.QueueDatagram(UnitTestIpPackets.InDatagram(UnitTestIpPackets.UdpPacket(40000, 53, [1], destination: "8.8.8.8")));
        await run.UntilAsync(() => run.Stream.Sent.Count == 1);

        Assert.AreEqual(13, UnitTestIpPackets.Parse(run.Stream.Sent[0]).IcmpCode);
        Assert.IsEmpty(run.Origin.Requests);
    }

    [TestMethod]
    public async Task RunAsync_UdpWhenTheRequestIsScopedToAnotherProtocol_GetsCode13()
    {
        await using var run = RunningTunnel.Start(Token, ipProtocol: 6);

        run.Stream.QueueDatagram(UnitTestIpPackets.InDatagram(UnitTestIpPackets.UdpPacket(40000, 5353, [1])));
        await run.UntilAsync(() => run.Stream.Sent.Count == 1);

        Assert.AreEqual(13, UnitTestIpPackets.Parse(run.Stream.Sent[0]).IcmpCode);
    }

    [TestMethod]
    public async Task RunAsync_IcmpToAnotherAddress_IsDroppedAndAnIcmpErrorGetsNoIcmpError()
    {
        await using var run = RunningTunnel.Start(Token);
        byte[] icmpError = [3, 3, 0, 0, 0, 0, 0, 0];
        var checksum = UnitTestIpPackets.Checksum(icmpError);
        icmpError[2] = (byte)(checksum >> 8);
        icmpError[3] = (byte)checksum;

        run.Stream.QueueDatagram(UnitTestIpPackets.InDatagram(UnitTestIpPackets.Ipv4(1, UnitTestIpPackets.Client, "127.0.0.1", UnitTestIpPackets.EchoRequest([]))));
        run.Stream.QueueDatagram(UnitTestIpPackets.InDatagram(UnitTestIpPackets.Ipv4(1, UnitTestIpPackets.Client, "127.0.0.1", icmpError, ttl: 1)));
        run.Stream.QueueDatagram(UnitTestIpPackets.InDatagram(UnitTestIpPackets.Ipv4(1, UnitTestIpPackets.Client, UnitTestIpPackets.Proxy, icmpError)));
        await run.DrainAsync();

        Assert.IsEmpty(run.Stream.Sent);
    }

    [TestMethod]
    public async Task RunAsync_EchoRequestWithABadChecksum_IsDropped()
    {
        await using var run = RunningTunnel.Start(Token);
        var request = UnitTestIpPackets.EchoRequest([1]);
        request[3] ^= 0xFF;

        run.Stream.QueueDatagram(UnitTestIpPackets.InDatagram(UnitTestIpPackets.Ipv4(1, UnitTestIpPackets.Client, UnitTestIpPackets.Proxy, request)));
        await run.DrainAsync();

        Assert.IsEmpty(run.Stream.Sent);
    }

    [TestMethod]
    public async Task RunAsync_PacketsThatAreMalformedFragmentsOrFromAWrongSource_AreDroppedWithNoAnswer()
    {
        await using var run = RunningTunnel.Start(Token);
        var udp = UnitTestIpPackets.Udp(40000, 5353, [1], UnitTestIpPackets.Client, "127.0.0.1");
        List<byte[]> payloads =
        [
            [],
            [0x00],
            [0x00, .. new byte[19]],
            [0x00, .. UnitTestIpPackets.Ipv4(17, UnitTestIpPackets.Client, "127.0.0.1", udp, version: 6)],
            [0x00, .. UnitTestIpPackets.Ipv4(17, UnitTestIpPackets.Client, "127.0.0.1", udp, ihl: 6)],
            [0x00, .. UnitTestIpPackets.Ipv4(17, UnitTestIpPackets.Client, "127.0.0.1", udp, breakChecksum: true)],
            [0x00, .. UnitTestIpPackets.Ipv4(17, UnitTestIpPackets.Client, "127.0.0.1", udp, totalLengthDelta: 5)],
            [0x00, .. UnitTestIpPackets.Ipv4(17, UnitTestIpPackets.Client, "127.0.0.1", udp, flagsAndOffset: 0x2000)],
            [0x00, .. UnitTestIpPackets.Ipv4(17, UnitTestIpPackets.Client, "127.0.0.1", udp, flagsAndOffset: 0x0008)],
            [0x00, .. UnitTestIpPackets.UdpPacket(40000, 5353, [1], source: "10.78.0.9")],
            [0x01, .. UnitTestIpPackets.UdpPacket(40000, 5353, [1])],
            [0x00, .. UnitTestIpPackets.Ipv4(17, UnitTestIpPackets.Client, "127.0.0.1", UnitTestIpPackets.Udp(40000, 5353, [1], UnitTestIpPackets.Client, "127.0.0.1", breakChecksum: true))],
            [0x00, .. UnitTestIpPackets.UdpPacket(40000, 0, [1])],
        ];

        foreach (var payload in payloads)
        {
            run.Stream.QueueDatagram(payload);
        }

        await run.DrainAsync();

        Assert.IsEmpty(run.Stream.Sent);
        Assert.IsEmpty(run.Origin.Requests);
    }

    [TestMethod]
    public async Task RunAsync_OtherCapsules_AreIgnored()
    {
        await using var run = RunningTunnel.Start(Token);

        run.Stream.QueueCapsule(MasqueIpCapsules.RouteAdvertisementType, []);
        run.Stream.QueueCapsule(0x1234, [1]);
        run.Stream.EndCapsules();
        await run.Running.WaitAsync(TimeSpan.FromSeconds(30), Token);

        Assert.HasCount(2, run.Stream.WrittenCapsules);
        Assert.IsFalse(run.Tunnel.IsAborted);
    }

    [TestMethod]
    public async Task RunAsync_RequestStreamEnds_EndsTheTunnelAndClosesItsFlows()
    {
        await using var run = RunningTunnel.Start(Token);
        run.Stream.QueueDatagram(UnitTestIpPackets.InDatagram(UnitTestIpPackets.UdpPacket(40000, 5353, [1])));
        await run.UntilAsync(() => run.Origin.Flows.Count == 1 && run.Origin.Flows[0].SentDatagrams.Count == 1);

        run.Stream.EndCapsules();

        await run.Running.WaitAsync(TimeSpan.FromSeconds(30), Token);
        Assert.IsTrue(run.Origin.Flows[0].Disposed);
    }

    [TestMethod]
    public async Task RunAsync_SessionEnds_EndsTheTunnel()
    {
        await using var run = RunningTunnel.Start(Token);

        run.Stream.EndDatagrams();

        await run.Running.WaitAsync(TimeSpan.FromSeconds(30), Token);
    }

    [TestMethod]
    public async Task RunAsync_ConnectionCancelled_EndsTheTunnel()
    {
        using var connection = new CancellationTokenSource();
        await using var run = RunningTunnel.Start(Token, connectionToken: connection.Token);

        await connection.CancelAsync();

        await run.Running.WaitAsync(TimeSpan.FromSeconds(30), Token);
    }

    [TestMethod]
    public void Constants_AreTheDecisionsValues()
    {
        Assert.AreEqual(TimeSpan.FromSeconds(120), MasqueIpTunnel.FlowIdleTimeout);
        Assert.AreEqual(64, MasqueIpTunnel.MaximumFlows);
        Assert.AreEqual(0UL, MasqueIpTunnel.IpPacketContextId);
    }

    [TestMethod]
    public void Default_Settings_AreTheAddressesOfTheDecision()
    {
        var settings = MasqueIpSettings.Default;

        Assert.AreEqual(IPAddress.Parse("10.78.0.1"), settings.TunnelAddress);
        Assert.AreEqual(IPAddress.Parse("10.78.0.2"), settings.ClientAddress);
        Assert.AreEqual((IPAddress.Parse("127.0.0.0"), 8), settings.AllowedRanges.Single());
    }

    internal sealed class RunningTunnel : IAsyncDisposable
    {
        private readonly CancellationToken token;
        private readonly CancellationTokenSource stop;

        private RunningTunnel(CancellationToken token, CancellationTokenSource stop)
        {
            this.token = token;
            this.stop = stop;
        }

        public UnitTestMasqueTunnelStream Stream { get; } = new();

        public InMemoryUdpOriginConnector Origin { get; } = new();

        public RecordingExchangeLog Log { get; } = new();

        public MasqueIpTunnel Tunnel { get; private set; } = null!;

        public Task Running { get; private set; } = null!;

        public static RunningTunnel Start(
            CancellationToken token,
            string target = "*",
            int ipProtocol = MasquePathClass.AnyIpProtocol,
            IUdpOriginConnector? connector = null,
            TimeProvider? clock = null,
            CancellationToken connectionToken = default,
            MasqueIpSettings? ipSettings = null,
            MasqueTunnelListeners? listeners = null)
        {
            var stop = CancellationTokenSource.CreateLinkedTokenSource(token, connectionToken);
            var run = new RunningTunnel(token, stop);
            var settings = ipSettings ?? MasqueIpSettings.Default;
            var scope = MasqueIpScope.TryCreate(target, ipProtocol, settings, out _)!;
            var provider = clock ?? new ManualTimeProvider(new DateTimeOffset(2026, 12, 11, 12, 0, 0, TimeSpan.Zero));
            run.Tunnel = new MasqueIpTunnel(run.Stream, connector ?? run.Origin, settings, scope, TimeSpan.FromSeconds(30), provider, run.Log, listeners);
            run.Running = run.Tunnel.RunAsync(stop.Token);
            return run;
        }

        public async Task UntilAsync(Func<bool> condition)
        {
            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(token);
            timeout.CancelAfter(TimeSpan.FromSeconds(30));
            while (!condition())
            {
                await Task.Delay(1, timeout.Token);
            }
        }

        // Ends the capsule stream after everything queued before, and waits for the tunnel to finish handling it.
        public async Task DrainAsync()
        {
            Stream.EndDatagrams();
            await Running.WaitAsync(TimeSpan.FromSeconds(30), token);
        }

        public async ValueTask DisposeAsync()
        {
            await stop.CancelAsync();
            await Running.WaitAsync(TimeSpan.FromSeconds(30), CancellationToken.None);
            stop.Dispose();
        }
    }
}
