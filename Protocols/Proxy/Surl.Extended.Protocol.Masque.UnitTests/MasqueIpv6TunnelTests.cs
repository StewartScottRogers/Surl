using System.Net;
using Surl.Protocol.Abstractions;

namespace Surl.Extended.Protocol.Masque;

/// <summary>
/// IPv6 inside the CONNECT-IP relay (RFC 9484 sections 4.7 and 6, RFC 8200, RFC 4443) with no QUIC: the capsules, the UDP gateway, ICMPv6
/// answers, and the drops. The packets are written by hand in <see cref="UnitTestIpPackets"/>, never by the codecs they check.
/// </summary>
[TestClass]
public sealed class MasqueIpv6TunnelTests
{
    private static readonly MasqueIpSettings Settings = MasqueIpSettings.DefaultWithIpv6;

    public TestContext TestContext { get; set; } = null!;

    private CancellationToken Token => TestContext.CancellationToken;

    private MasqueIpTunnelTests.RunningTunnel Start(string target = "*", int ipProtocol = MasquePathClass.AnyIpProtocol, MasqueIpSettings? settings = null, IUdpOriginConnector? connector = null) =>
        MasqueIpTunnelTests.RunningTunnel.Start(Token, target, ipProtocol, connector, ipSettings: settings ?? Settings);

    [TestMethod]
    public async Task RunAsync_Start_AssignsBothAddressesAndAdvertisesTheIpv4RangesThenTheIpv6Ones()
    {
        await using var run = Start();

        await run.UntilAsync(() => run.Stream.WrittenCapsules.Count == 2);

        Assert.AreEqual(
            "00" + "04" + "0A4E0002" + "20" + "00" + "06" + "FD780000000000000000000000000002" + "80",
            Convert.ToHexString(run.Stream.WrittenCapsules[0].Value),
            "RFC 9484 section 4.7.1: request ID 0, then each address with its IP version and full prefix length.");
        Assert.AreEqual(
            "04" + "7F000000" + "7FFFFFFF" + "00" + "06" + "00000000000000000000000000000001" + "00000000000000000000000000000001" + "00",
            Convert.ToHexString(run.Stream.WrittenCapsules[1].Value),
            "RFC 9484 section 4.7.3: IPv4 ranges first, then IPv6 ones, each with its version, start, end and protocol.");
    }

    [TestMethod]
    public async Task RunAsync_Ipv6TargetAndProtocol_AdvertisesThatOneAddress()
    {
        await using var run = Start(target: "::1", ipProtocol: 17);

        await run.UntilAsync(() => run.Stream.WrittenCapsules.Count == 2);

        Assert.AreEqual("06" + "00000000000000000000000000000001" + "00000000000000000000000000000001" + "11", Convert.ToHexString(run.Stream.WrittenCapsules[1].Value));
    }

    [TestMethod]
    public async Task RunAsync_Ipv6UdpPacket_ReachesTheTargetAndTheReplyReturnsAsAnIpv6UdpPacketWithAChecksum()
    {
        await using var run = Start();

        run.Stream.QueueDatagram(UnitTestIpPackets.InDatagram(UnitTestIpPackets.UdpPacket6(40000, 5353, [1, 2, 3])));
        await run.UntilAsync(() => run.Origin.Flows.Count == 1 && run.Origin.Flows[0].SentDatagrams.Count == 1);
        run.Origin.Flows[0].DeliverFromOrigin(new byte[] { 9, 8, 7, 6, 5 });
        await run.UntilAsync(() => run.Stream.Sent.Count == 1);

        Assert.AreEqual("::1", run.Origin.Requests.Single().Host);
        Assert.AreEqual(5353, run.Origin.Requests.Single().Port);
        CollectionAssert.AreEqual(new byte[] { 1, 2, 3 }, run.Origin.Flows[0].SentDatagrams[0]);
        var reply = UnitTestIpPackets.Parse6(run.Stream.Sent[0]);
        Assert.AreEqual("::1", reply.Source);
        Assert.AreEqual(UnitTestIpPackets.Client6, reply.Destination);
        Assert.AreEqual(64, reply.HopLimit);
        var (sourcePort, destinationPort, payload) = UnitTestIpPackets.ParseUdp6(reply);
        Assert.AreEqual(5353, sourcePort);
        Assert.AreEqual(40000, destinationPort);
        CollectionAssert.AreEqual(new byte[] { 9, 8, 7, 6, 5 }, payload);
        Assert.AreEqual(1, run.Tunnel.DatagramsFromClient);
        Assert.AreEqual(1, run.Tunnel.DatagramsToClient);
        Assert.AreEqual(run.Stream.Sent[0].Length - 1, run.Tunnel.BytesToClient);
    }

    [TestMethod]
    public async Task RunAsync_Ipv6AndIpv4Flows_AreServedSideBySideAndShareTheFlowLimit()
    {
        await using var run = Start();

        run.Stream.QueueDatagram(UnitTestIpPackets.InDatagram(UnitTestIpPackets.UdpPacket(40000, 5353, [1])));
        run.Stream.QueueDatagram(UnitTestIpPackets.InDatagram(UnitTestIpPackets.UdpPacket6(40000, 5353, [2])));
        await run.UntilAsync(() => run.Origin.Flows.Count == 2 && run.Origin.Flows.All(flow => flow.SentDatagrams.Count == 1));
        run.Origin.Flows[1].DeliverFromOrigin(new byte[] { 4 });
        run.Origin.Flows[0].DeliverFromOrigin(new byte[] { 3 });
        await run.UntilAsync(() => run.Stream.Sent.Count == 2);

        var families = run.Stream.Sent.Select(sent => sent[1] >> 4).Order().ToArray();
        CollectionAssert.AreEqual(new[] { 4, 6 }, families, "One reply in each family.");
    }

    [TestMethod]
    public async Task RunAsync_SixtyFourFlowsAreServedAndTheSixtyFifthIpv6OneGetsCode1()
    {
        await using var run = Start();

        for (ushort port = 1; port <= MasqueIpTunnel.MaximumFlows + 1; port++)
        {
            run.Stream.QueueDatagram(UnitTestIpPackets.InDatagram(UnitTestIpPackets.UdpPacket6((ushort)(40000 + port), 5353, [1])));
        }

        await run.UntilAsync(() => run.Stream.Sent.Count == 1);

        Assert.HasCount(MasqueIpTunnel.MaximumFlows, run.Origin.Flows);
        var error = UnitTestIpPackets.Parse6(run.Stream.Sent[0]);
        Assert.AreEqual((1, 1), (error.IcmpType, error.IcmpCode));
    }

    [TestMethod]
    [DataRow(OriginConnectionFailure.NotAllowed, 1, DisplayName = "Refused by the rule: administratively prohibited")]
    [DataRow(OriginConnectionFailure.Unreachable, 3, DisplayName = "Unreachable: address unreachable")]
    public async Task RunAsync_Ipv6UdpToADestinationTheSeamRefuses_GetsDestinationUnreachable(OriginConnectionFailure failure, int code)
    {
        await using var run = Start();
        run.Origin.Refuse("::1", 53, failure);

        run.Stream.QueueDatagram(UnitTestIpPackets.InDatagram(UnitTestIpPackets.UdpPacket6(40000, 53, [1])));
        await run.UntilAsync(() => run.Stream.Sent.Count == 1);

        var error = UnitTestIpPackets.Parse6(run.Stream.Sent[0]);
        Assert.AreEqual(UnitTestIpPackets.Proxy6, error.Source);
        Assert.AreEqual(UnitTestIpPackets.Client6, error.Destination);
        Assert.AreEqual(58, error.NextHeader);
        Assert.AreEqual((1, code), (error.IcmpType, error.IcmpCode));
        CollectionAssert.AreEqual(UnitTestIpPackets.UdpPacket6(40000, 53, [1]), error.Payload[8..], "RFC 4443 section 3.1: as much of the offending packet as fits.");
    }

    [TestMethod]
    public async Task RunAsync_EchoRequestToTheTunnelAddress_GetsAnEchoReplyWithTheChecksumWorkedByHand()
    {
        await using var run = Start();
        byte[] request = [0x80, 0x00, 0x83, 0xC3, 0x01, 0x02, 0x00, 0x03];

        run.Stream.QueueDatagram(UnitTestIpPackets.InDatagram(UnitTestIpPackets.Ipv6(58, UnitTestIpPackets.Client6, UnitTestIpPackets.Proxy6, request)));
        await run.UntilAsync(() => run.Stream.Sent.Count == 1);

        // RFC 8200 section 8.1 pseudo-header for fd78::1 to fd78::2, length 8, next header 58: 0xFD78 + 1 + 0xFD78 + 2 + 8 + 0x3A = 0x1FB35.
        // The message words 0x8100 + 0x0102 + 0x0003 = 0x8205 make 0x27D3A; folded 0x7D3C; complemented 0x82C3 (RFC 1071).
        var reply = UnitTestIpPackets.Parse6(run.Stream.Sent[0]);
        Assert.AreEqual(UnitTestIpPackets.Proxy6, reply.Source);
        Assert.AreEqual(UnitTestIpPackets.Client6, reply.Destination);
        Assert.AreEqual("8100" + "82C3" + "0102" + "0003", Convert.ToHexString(reply.Payload));
    }

    [TestMethod]
    public async Task RunAsync_EchoRequestWithData_ComesBackWithTheDataAndAHoldingChecksum()
    {
        await using var run = Start();

        run.Stream.QueueDatagram(UnitTestIpPackets.InDatagram(UnitTestIpPackets.Ipv6(58, UnitTestIpPackets.Client6, UnitTestIpPackets.Proxy6, UnitTestIpPackets.EchoRequest6([0xAA, 0xBB, 0xCC]))));
        await run.UntilAsync(() => run.Stream.Sent.Count == 1);

        var reply = UnitTestIpPackets.Parse6(run.Stream.Sent[0]);
        Assert.AreEqual(129, reply.IcmpType);
        Assert.AreEqual("0102" + "0003" + "AABBCC", Convert.ToHexString(reply.Payload[4..]));
    }

    [TestMethod]
    [DataRow(17, 1, 4, DisplayName = "UDP to the proxy: port unreachable, code 4")]
    [DataRow(6, 1, 1, DisplayName = "TCP to the proxy: administratively prohibited, code 1")]
    public async Task RunAsync_UdpOrTcpToTheTunnelAddress_GetsDestinationUnreachable(int nextHeader, int type, int code)
    {
        await using var run = Start();

        run.Stream.QueueDatagram(UnitTestIpPackets.InDatagram(UnitTestIpPackets.Ipv6((byte)nextHeader, UnitTestIpPackets.Client6, UnitTestIpPackets.Proxy6, new byte[12])));
        await run.UntilAsync(() => run.Stream.Sent.Count == 1);

        var error = UnitTestIpPackets.Parse6(run.Stream.Sent[0]);
        Assert.AreEqual((type, code), (error.IcmpType, error.IcmpCode));
        Assert.AreEqual(UnitTestIpPackets.Proxy6, error.Source);
    }

    [TestMethod]
    [DataRow(UnitTestIpPackets.Proxy6, DisplayName = "To the proxy")]
    [DataRow("::1", DisplayName = "To a relayed address")]
    public async Task RunAsync_UnrecognizedNextHeader_GetsParameterProblemCode1PointingAtTheNextHeaderField(string destination)
    {
        await using var run = Start();

        run.Stream.QueueDatagram(UnitTestIpPackets.InDatagram(UnitTestIpPackets.Ipv6(47, UnitTestIpPackets.Client6, destination, new byte[12])));
        await run.UntilAsync(() => run.Stream.Sent.Count == 1);

        var error = UnitTestIpPackets.Parse6(run.Stream.Sent[0]);
        Assert.AreEqual((4, 1), (error.IcmpType, error.IcmpCode), "RFC 8200 section 4: Parameter Problem, code 1.");
        Assert.AreEqual("00000006", Convert.ToHexString(error.Payload[4..8]), "The pointer is the offset of the Next Header field, 6.");
    }

    [TestMethod]
    public async Task RunAsync_TcpToARelayedAddress_GetsDestinationUnreachableCode1()
    {
        await using var run = Start();

        run.Stream.QueueDatagram(UnitTestIpPackets.InDatagram(UnitTestIpPackets.Ipv6(6, UnitTestIpPackets.Client6, "::1", new byte[20])));
        await run.UntilAsync(() => run.Stream.Sent.Count == 1);

        var error = UnitTestIpPackets.Parse6(run.Stream.Sent[0]);
        Assert.AreEqual((1, 1), (error.IcmpType, error.IcmpCode));
        Assert.AreEqual(UnitTestIpPackets.Proxy6, error.Source);
    }

    [TestMethod]
    public async Task RunAsync_UdpToAnAddressOutsideTheRoutes_GetsCode1AndTheQuoteStopsAt1280BytesInAll()
    {
        await using var run = Start();

        run.Stream.QueueDatagram(UnitTestIpPackets.InDatagram(UnitTestIpPackets.UdpPacket6(40000, 53, new byte[1300], destination: "2001:db8::1")));
        await run.UntilAsync(() => run.Stream.Sent.Count == 1);

        var error = UnitTestIpPackets.Parse6(run.Stream.Sent[0]);
        Assert.AreEqual((1, 1), (error.IcmpType, error.IcmpCode));
        Assert.AreEqual(1280, error.Packet.Length, "RFC 4443 section 2.4 (c): the error packet is no longer than the minimum MTU.");
        Assert.IsEmpty(run.Origin.Requests);
    }

    [TestMethod]
    public async Task RunAsync_UdpWhenTheRequestIsScopedToAnotherProtocol_GetsCode1()
    {
        await using var run = Start(ipProtocol: 6);

        run.Stream.QueueDatagram(UnitTestIpPackets.InDatagram(UnitTestIpPackets.UdpPacket6(40000, 5353, [1])));
        await run.UntilAsync(() => run.Stream.Sent.Count == 1);

        Assert.AreEqual(1, UnitTestIpPackets.Parse6(run.Stream.Sent[0]).IcmpCode);
    }

    [TestMethod]
    [DataRow(1, DisplayName = "Hop limit 1")]
    [DataRow(0, DisplayName = "Hop limit 0")]
    public async Task RunAsync_Ipv6UdpWithAnExpiredHopLimit_GetsTimeExceededCode0(int hopLimit)
    {
        await using var run = Start();

        run.Stream.QueueDatagram(UnitTestIpPackets.InDatagram(UnitTestIpPackets.UdpPacket6(40000, 5353, [1], hopLimit: (byte)hopLimit)));
        await run.UntilAsync(() => run.Stream.Sent.Count == 1);

        var error = UnitTestIpPackets.Parse6(run.Stream.Sent[0]);
        Assert.AreEqual((3, 0), (error.IcmpType, error.IcmpCode), "RFC 4443 section 3.3: hop limit exceeded in transit.");
        Assert.AreEqual(UnitTestIpPackets.Proxy6, error.Source);
        Assert.IsEmpty(run.Origin.Requests, "Nothing is relayed.");
    }

    [TestMethod]
    public async Task RunAsync_IcmpToAnotherAddressAndMulticastDestinations_AreDroppedWithNoAnswer()
    {
        await using var run = Start();

        run.Stream.QueueDatagram(UnitTestIpPackets.InDatagram(UnitTestIpPackets.Ipv6(58, UnitTestIpPackets.Client6, "::1", UnitTestIpPackets.EchoRequest6([], destination: "::1"))));
        run.Stream.QueueDatagram(UnitTestIpPackets.InDatagram(UnitTestIpPackets.UdpPacket6(40000, 5353, [1], destination: "ff02::1")));
        run.Stream.QueueDatagram(UnitTestIpPackets.InDatagram(UnitTestIpPackets.Ipv6(6, UnitTestIpPackets.Client6, "ff05::2", new byte[20])));
        await run.DrainAsync();

        Assert.IsEmpty(run.Stream.Sent, "RFC 4443 section 2.4 (e.3): no error answers a multicast destination.");
        Assert.IsEmpty(run.Origin.Requests);
    }

    [TestMethod]
    public async Task RunAsync_EchoRequestWithABadChecksumOrAnIcmpv6ErrorToTheProxy_IsDropped()
    {
        await using var run = Start();
        var request = UnitTestIpPackets.EchoRequest6([1]);
        request[3] ^= 0xFF;

        run.Stream.QueueDatagram(UnitTestIpPackets.InDatagram(UnitTestIpPackets.Ipv6(58, UnitTestIpPackets.Client6, UnitTestIpPackets.Proxy6, request)));
        run.Stream.QueueDatagram(UnitTestIpPackets.InDatagram(UnitTestIpPackets.Ipv6(58, UnitTestIpPackets.Client6, UnitTestIpPackets.Proxy6, [1, 4, 0, 0, 0, 0, 0, 0])));
        await run.DrainAsync();

        Assert.IsEmpty(run.Stream.Sent);
    }

    [TestMethod]
    public async Task RunAsync_MalformedIpv6Packets_AreDroppedWithNoAnswer()
    {
        await using var run = Start();
        var udp = UnitTestIpPackets.Udp6(40000, 5353, [1], UnitTestIpPackets.Client6, "::1");
        List<byte[]> packets =
        [
            [0x60],
            new byte[39].Select((_, index) => index == 0 ? (byte)0x60 : (byte)0).ToArray(),
            UnitTestIpPackets.Ipv6(17, UnitTestIpPackets.Client6, "::1", udp, payloadLengthDelta: 5),
            UnitTestIpPackets.Ipv6(0, UnitTestIpPackets.Client6, "::1", [17, 0, 0, 0, 0, 0, 0, 0, .. udp]),
            UnitTestIpPackets.Ipv6(44, UnitTestIpPackets.Client6, "::1", [17, 0, 0, 0, 0, 0, 0, 1, .. udp]),
            UnitTestIpPackets.Ipv6(17, "fd78::9", "::1", UnitTestIpPackets.Udp6(40000, 5353, [1], "fd78::9", "::1")),
            UnitTestIpPackets.Ipv6(17, UnitTestIpPackets.Client6, "::1", UnitTestIpPackets.Udp6(40000, 5353, [1], UnitTestIpPackets.Client6, "::1", breakChecksum: true)),
            UnitTestIpPackets.Ipv6(17, UnitTestIpPackets.Client6, "::1", UnitTestIpPackets.Udp6(40000, 5353, [1], UnitTestIpPackets.Client6, "::1", omitChecksum: true)),
            UnitTestIpPackets.UdpPacket6(40000, 0, [1]),
            UnitTestIpPackets.Ipv6(17, UnitTestIpPackets.Client6, "::1", udp[..5]),
        ];

        foreach (var packet in packets)
        {
            run.Stream.QueueDatagram(UnitTestIpPackets.InDatagram(packet));
        }

        await run.DrainAsync();

        Assert.IsEmpty(run.Stream.Sent);
        Assert.IsEmpty(run.Origin.Requests);
    }

    [TestMethod]
    public async Task RunAsync_Ipv6PaddingAfterThePayload_IsIgnored()
    {
        await using var run = Start();

        run.Stream.QueueDatagram(UnitTestIpPackets.InDatagram([.. UnitTestIpPackets.UdpPacket6(40000, 5353, [1]), 0, 0, 0]));
        await run.UntilAsync(() => run.Origin.Flows.Count == 1 && run.Origin.Flows[0].SentDatagrams.Count == 1);
    }

    [TestMethod]
    public async Task RunAsync_Ipv6PacketWhenTheTunnelCarriesNoIpv6_IsDropped()
    {
        await using var run = Start(settings: MasqueIpSettings.Default);

        run.Stream.QueueDatagram(UnitTestIpPackets.InDatagram(UnitTestIpPackets.UdpPacket6(40000, 5353, [1])));
        await run.DrainAsync();

        Assert.IsEmpty(run.Stream.Sent);
        Assert.IsEmpty(run.Origin.Requests);
        Assert.AreEqual(1, run.Tunnel.DatagramsFromClient, "It was received, then dropped.");
    }

    [TestMethod]
    public async Task RunAsync_AddressRequests_GrantOneAddressOfEachFamilyAndRejectTheRest()
    {
        await using var run = Start();
        await run.UntilAsync(() => run.Stream.WrittenCapsules.Count == 2);

        run.Stream.QueueCapsule(
            MasqueIpCapsules.AddressRequestType,
            Convert.FromHexString(
                "01" + "06" + "00000000000000000000000000000000" + "80"
                + "02" + "06" + "00000000000000000000000000000000" + "80"
                + "03" + "04" + "00000000" + "20"
                + "04" + "06" + "FD780000000000000000000000000009" + "80"
                + "05" + "04" + "0A4E0002" + "20"));
        await run.UntilAsync(() => run.Stream.WrittenCapsules.Count == 3);

        Assert.AreEqual(
            "01" + "06" + "FD780000000000000000000000000002" + "80"
            + "02" + "06" + "00000000000000000000000000000000" + "80"
            + "03" + "04" + "0A4E0002" + "20"
            + "04" + "06" + "00000000000000000000000000000000" + "80"
            + "05" + "04" + "00000000" + "20",
            Convert.ToHexString(run.Stream.WrittenCapsules[2].Value));
    }

    [TestMethod]
    public async Task RunAsync_Ipv6RequestForTheAssignedAddress_IsGranted()
    {
        await using var run = Start();
        await run.UntilAsync(() => run.Stream.WrittenCapsules.Count == 2);

        run.Stream.QueueCapsule(MasqueIpCapsules.AddressRequestType, Convert.FromHexString("07" + "06" + "FD780000000000000000000000000002" + "80"));
        await run.UntilAsync(() => run.Stream.WrittenCapsules.Count == 3);

        Assert.AreEqual("07" + "06" + "FD780000000000000000000000000002" + "80", Convert.ToHexString(run.Stream.WrittenCapsules[2].Value));
    }

    [TestMethod]
    public async Task RunAsync_Ipv6PacketInADatagramCapsule_ReachesTheTarget()
    {
        await using var run = Start();

        run.Stream.QueueCapsule(Surl.Http3.Http3Capsule.DatagramType, UnitTestIpPackets.InDatagram(UnitTestIpPackets.UdpPacket6(40000, 5353, [1])));

        await run.UntilAsync(() => run.Origin.Flows.Count == 1 && run.Origin.Flows[0].SentDatagrams.Count == 1);
    }

    [TestMethod]
    public void IsIpv6Enabled_NeedsBothIpv6Addresses()
    {
        Assert.IsFalse(MasqueIpSettings.Default.IsIpv6Enabled);
        Assert.IsFalse((MasqueIpSettings.Default with { TunnelAddressV6 = IPAddress.Parse("fd78::1") }).IsIpv6Enabled);
        Assert.IsFalse((MasqueIpSettings.Default with { ClientAddressV6 = IPAddress.Parse("fd78::2") }).IsIpv6Enabled);
        Assert.IsTrue(MasqueIpSettings.DefaultWithIpv6.IsIpv6Enabled);
        Assert.AreEqual(IPAddress.Parse("fd78::1"), MasqueIpSettings.DefaultWithIpv6.TunnelAddressV6);
        Assert.AreEqual(IPAddress.Parse("fd78::2"), MasqueIpSettings.DefaultWithIpv6.ClientAddressV6);
    }
}
