using Surl.Protocol.Abstractions;

namespace Surl.Extended.Protocol.Masque;

/// <summary>CONNECT-IP (RFC 9484) over an in-memory HTTP/3 client: the answer, the setup capsules, the UDP gateway, the refusals, the aborts and the events.</summary>
[TestClass]
public sealed class MasqueConnectIpTests
{
    private const string SetupCapsules = "01" + "07" + "00" + "04" + "0A4E0002" + "20" + "03" + "0A" + "04" + "7F000000" + "7FFFFFFF" + "00";

    public TestContext TestContext { get; set; } = null!;

    private CancellationToken Token => TestContext.CancellationToken;

    [TestMethod]
    public async Task Connect_IpTemplate_Is200WithCapsuleProtocolThenAddressAssignAndRouteAdvertisement()
    {
        using var client = new Http3TestQuicClient(UnitTestMasque.ClientOfferingDatagramFrames);
        var server = await UnitTestMasque.StartAsync(client, Token);

        var response = await UnitTestMasque.ConnectIpAsync(client, Token);
        await UnitTestMasque.UntilAsync(client, () => client.Response(0).Body.Count >= SetupCapsules.Length / 2, Token);

        Assert.AreEqual("200", response.Status);
        CollectionAssert.Contains(response.RegularFields, "capsule-protocol: ?1");
        Assert.AreEqual(SetupCapsules, Convert.ToHexString([.. client.Response(0).Body]));
        Assert.IsEmpty(server.Origin.Requests, "CONNECT-IP opens no flow until a packet needs one.");
    }

    [TestMethod]
    public async Task Packet_UdpInAQuicDatagram_ReachesTheTargetAndTheReplyComesBackAsAnIpv4UdpPacket()
    {
        using var client = new Http3TestQuicClient(UnitTestMasque.ClientOfferingDatagramFrames);
        var server = await UnitTestMasque.StartAsync(client, Token);
        await UnitTestMasque.ConnectIpAsync(client, Token);

        UnitTestMasque.SendDatagram(client, "00" + "00" + Convert.ToHexString(UnitTestIpPackets.UdpPacket(40000, 5353, [0xAA, 0xBB])));
        await UnitTestMasque.UntilAsync(client, () => server.Origin.Flows.Count == 1 && server.Origin.Flows[0].SentDatagrams.Count == 1, Token);
        server.Origin.Flows[0].DeliverFromOrigin(new byte[] { 1, 2, 3 });
        await UnitTestMasque.UntilAsync(client, () => UnitTestMasque.SentDatagramsHex(client).Count == 1, Token);

        CollectionAssert.AreEqual(new byte[] { 0xAA, 0xBB }, server.Origin.Flows[0].SentDatagrams[0]);
        var sent = Convert.FromHexString(UnitTestMasque.SentDatagramsHex(client)[0]);
        Assert.AreEqual(0, sent[0], "Quarter stream ID 0.");
        var reply = UnitTestIpPackets.Parse(sent[1..]);
        Assert.AreEqual("127.0.0.1", reply.Source);
        CollectionAssert.AreEqual(new byte[] { 1, 2, 3 }, UnitTestIpPackets.ParseUdp(reply).Payload);
    }

    [TestMethod]
    public async Task Packet_Ipv6UdpInAQuicDatagram_ReachesTheTargetAndTheReplyComesBackAsAnIpv6UdpPacket()
    {
        using var client = new Http3TestQuicClient(UnitTestMasque.ClientOfferingDatagramFrames);
        var server = await UnitTestMasque.StartAsync(client, Token, ipSettings: MasqueIpSettings.DefaultWithIpv6);
        await UnitTestMasque.ConnectIpAsync(client, Token);

        UnitTestMasque.SendDatagram(client, "00" + "00" + Convert.ToHexString(UnitTestIpPackets.UdpPacket6(40000, 5353, [0xAA, 0xBB])));
        await UnitTestMasque.UntilAsync(client, () => server.Origin.Flows.Count == 1 && server.Origin.Flows[0].SentDatagrams.Count == 1, Token);
        server.Origin.Flows[0].DeliverFromOrigin(new byte[] { 1, 2, 3 });
        await UnitTestMasque.UntilAsync(client, () => UnitTestMasque.SentDatagramsHex(client).Count == 1, Token);

        Assert.AreEqual("::1", server.Origin.Requests.Single().Host);
        var reply = UnitTestIpPackets.Parse6(Convert.FromHexString(UnitTestMasque.SentDatagramsHex(client)[0])[1..]);
        Assert.AreEqual("::1", reply.Source);
        CollectionAssert.AreEqual(new byte[] { 1, 2, 3 }, UnitTestIpPackets.ParseUdp6(reply).Payload);
    }

    [TestMethod]
    public async Task Connect_IpTemplateWithIpv6_AssignsBothAddressesAndAdvertisesBothFamilies()
    {
        using var client = new Http3TestQuicClient(UnitTestMasque.ClientOfferingDatagramFrames);
        _ = await UnitTestMasque.StartAsync(client, Token, ipSettings: MasqueIpSettings.DefaultWithIpv6);
        const string expected =
            "01" + "1A" + "00" + "04" + "0A4E0002" + "20" + "00" + "06" + "FD780000000000000000000000000002" + "80"
            + "03" + "2C" + "04" + "7F000000" + "7FFFFFFF" + "00" + "06" + "00000000000000000000000000000001" + "00000000000000000000000000000001" + "00";

        await UnitTestMasque.ConnectIpAsync(client, Token);
        await UnitTestMasque.UntilAsync(client, () => client.Response(0).Body.Count >= expected.Length / 2, Token);

        Assert.AreEqual(expected, Convert.ToHexString([.. client.Response(0).Body]));
    }

    [TestMethod]
    public async Task Datagram_Ipv6PacketsGoThroughTheSameFaultPathAsIpv4Ones()
    {
        using var client = new Http3TestQuicClient(UnitTestMasque.ClientOfferingDatagramFrames);
        FaultRule drop = new("f9", FaultKind.Drop) { Scheme = "masque", Stage = FaultStage.Command, Command = "receive" };
        var server = await UnitTestMasque.StartAsync(client, Token, faults: new ScriptedFaultPlan(drop), ipSettings: MasqueIpSettings.DefaultWithIpv6);
        await UnitTestMasque.ConnectIpAsync(client, Token);

        UnitTestMasque.SendDatagram(client, "00" + "00" + Convert.ToHexString(UnitTestIpPackets.UdpPacket6(40000, 5353, [1])));
        await UnitTestMasque.UntilAsync(client, () => server.Events.Events.OfType<FaultAppliedEvent>().Any(), Token);

        Assert.IsEmpty(server.Origin.Requests, "The dropped IPv6 datagram opened no flow.");
        Assert.AreEqual(FaultKind.Drop, server.Events.Events.OfType<FaultAppliedEvent>().Single().Kind);
    }

    [TestMethod]
    public async Task Packet_EchoToTheTunnelAddressInADatagramCapsule_GetsAnEchoReplyInADatagramCapsule()
    {
        using var client = new Http3TestQuicClient(UnitTestMasque.ClientRefusingDatagramFrames);
        _ = await UnitTestMasque.StartAsync(client, Token);
        await UnitTestMasque.ConnectIpAsync(client, Token);
        var setupLength = SetupCapsules.Length / 2;
        await UnitTestMasque.UntilAsync(client, () => client.Response(0).Body.Count >= setupLength, Token);

        UnitTestMasque.SendDatagramCapsule(client, "00" + Convert.ToHexString(UnitTestIpPackets.Ipv4(1, UnitTestIpPackets.Client, UnitTestIpPackets.Proxy, UnitTestIpPackets.EchoRequest([7]))));
        await UnitTestMasque.UntilAsync(client, () => client.Response(0).Body.Count > setupLength, Token);

        var capsule = client.Response(0).Body.Skip(setupLength).ToArray();
        Assert.AreEqual(0, capsule[0], "A DATAGRAM capsule.");
        var reply = UnitTestIpPackets.Parse(capsule[2..]);
        Assert.AreEqual(UnitTestIpPackets.Proxy, reply.Source);
        Assert.AreEqual(0, reply.IcmpType);
    }

    [TestMethod]
    public async Task Capsule_AddressRequest_IsAnsweredWithAnAddressAssign()
    {
        using var client = new Http3TestQuicClient(UnitTestMasque.ClientOfferingDatagramFrames);
        _ = await UnitTestMasque.StartAsync(client, Token);
        await UnitTestMasque.ConnectIpAsync(client, Token);
        var setupLength = SetupCapsules.Length / 2;

        UnitTestMasque.SendCapsule(client, "02", "01" + "04" + "00000000" + "20");
        await UnitTestMasque.UntilAsync(client, () => client.Response(0).Body.Count >= setupLength + 9, Token);

        Assert.AreEqual("01" + "07" + "01" + "04" + "0A4E0002" + "20", Convert.ToHexString(client.Response(0).Body.Skip(setupLength).ToArray()));
    }

    [TestMethod]
    public async Task Capsule_AddressRequestWithNoAddress_ResetsTheStreamWithMessageError()
    {
        using var client = new Http3TestQuicClient(UnitTestMasque.ClientOfferingDatagramFrames);
        var server = await UnitTestMasque.StartAsync(client, Token);
        await UnitTestMasque.ConnectIpAsync(client, Token);

        UnitTestMasque.SendCapsule(client, "02", string.Empty);
        await UnitTestMasque.UntilAsync(client, () => client.ResetCode(0) is not null, Token);

        Assert.AreEqual((ulong)Http3ErrorCode.MessageError, client.ResetCode(0));
        await UnitTestMasque.UntilAsync(client, () => server.Tunnels.Any(tunnel => tunnel.State == MasqueTunnelEvent.Closed), Token);
    }

    [TestMethod]
    public async Task Events_OpenedThenClosedWithTheCounters()
    {
        using var client = new Http3TestQuicClient(UnitTestMasque.ClientOfferingDatagramFrames);
        var server = await UnitTestMasque.StartAsync(client, Token);
        await UnitTestMasque.ConnectIpAsync(client, Token, "/.well-known/masque/ip/127.0.0.0%2F24/17/");
        var packet = UnitTestIpPackets.Ipv4(1, UnitTestIpPackets.Client, UnitTestIpPackets.Proxy, UnitTestIpPackets.EchoRequest([]));

        UnitTestMasque.SendDatagram(client, "00" + "00" + Convert.ToHexString(packet));
        await UnitTestMasque.UntilAsync(client, () => UnitTestMasque.SentDatagramsHex(client).Count == 1, Token);
        client.Send(0, [], fin: true);
        await UnitTestMasque.UntilAsync(client, () => server.Tunnels.Any(tunnel => tunnel.State == MasqueTunnelEvent.Closed), Token);

        var opened = server.Tunnels[0];
        var closed = server.Tunnels[1];
        Assert.AreEqual(MasqueTunnelEvent.ConnectIp, opened.TunnelKind);
        Assert.AreEqual(MasqueTunnelEvent.Opened, opened.State);
        Assert.AreEqual("127.0.0.0/24 17", opened.Target);
        Assert.AreEqual(MasqueTunnelEvent.Closed, closed.State);
        Assert.AreEqual(1, closed.DatagramsFromClient);
        Assert.AreEqual(1, closed.DatagramsToClient);
        Assert.AreEqual(packet.Length, closed.BytesFromClient);
        await UnitTestMasque.UntilAsync(client, () => client.Response(0).Fin, Token);
    }

    [TestMethod]
    [DataRow("/.well-known/masque/ip/8.8.8.8/*/", "403", "destination_ip_prohibited", "8.8.8.8 any")]
    [DataRow("/.well-known/masque/ip/target.example/*/", "502", "destination_not_found", "target.example any")]
    [DataRow("/.well-known/masque/ip/2001%3Adb8%3A%3A42/*/", "502", "destination_ip_unroutable", "2001:db8::42 any")]
    public async Task Connect_TargetThatCannotBeServed_IsRefusedWithProxyStatusAndNoBody(string path, string status, string errorType, string target)
    {
        using var client = new Http3TestQuicClient(UnitTestMasque.ClientOfferingDatagramFrames);
        var server = await UnitTestMasque.StartAsync(client, Token);

        var response = await UnitTestMasque.ConnectIpAsync(client, Token, path);
        await UnitTestMasque.UntilAsync(client, () => client.Response(0).Fin && server.Tunnels.Count > 0, Token);

        Assert.AreEqual(status, response.Status);
        CollectionAssert.Contains(response.RegularFields, $"proxy-status: surl; error={errorType}");
        Assert.IsEmpty(client.Response(0).Body);
        var refused = server.Tunnels.Single();
        Assert.AreEqual(MasqueTunnelEvent.Refused, refused.State);
        Assert.AreEqual(MasqueTunnelEvent.ConnectIp, refused.TunnelKind);
        Assert.AreEqual(target, refused.Target);
    }

    [TestMethod]
    [DataRow(UnitTestMasque.UdpPath, "connect-ip", DisplayName = "connect-ip on the udp template")]
    [DataRow(UnitTestMasque.IpPath, "connect-udp", DisplayName = "connect-udp on the ip template")]
    [DataRow("/.well-known/masque/ip/*/x/", "connect-ip", DisplayName = "A malformed ipproto")]
    public async Task Connect_WrongTemplateOrMalformedVariable_Is400(string path, string protocol)
    {
        using var client = new Http3TestQuicClient(UnitTestMasque.ClientOfferingDatagramFrames);
        _ = await UnitTestMasque.StartAsync(client, Token);

        var response = await UnitTestMasque.ConnectIpAsync(client, Token, path, protocol);

        Assert.AreEqual("400", response.Status);
    }

    [TestMethod]
    public async Task ServeStreamWithoutSession_IsNeverNeeded_CompletesAtOnce()
    {
        var handler = new MasqueConnectIpHandler(null!, new InMemoryUdpOriginConnector(), MasqueIpSettings.Default, null!);

        await handler.ServeStreamWithoutSessionAsync(null!, Token);

        Assert.AreEqual("connect-ip", handler.Protocol);
        Assert.IsNull(handler.BidirectionalStreamSignal);
        Assert.IsNull(handler.UnidirectionalStreamType);
    }
}
