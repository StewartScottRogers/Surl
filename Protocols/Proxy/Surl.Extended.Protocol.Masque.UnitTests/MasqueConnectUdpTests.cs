using Surl.Protocol.Abstractions;
using Surl.Quic;

namespace Surl.Extended.Protocol.Masque;

/// <summary>CONNECT-UDP (RFC 9298) over an in-memory HTTP/3 client: the answer, the relay both ways, the drops, the ends and the events.</summary>
[TestClass]
public sealed class MasqueConnectUdpTests
{
    public TestContext TestContext { get; set; } = null!;

    private CancellationToken Token => TestContext.CancellationToken;

    [TestMethod]
    public async Task Connect_ValidTemplate_Is200WithCapsuleProtocolAndOpensAFlowToTheTarget()
    {
        using var client = new Http3TestQuicClient(UnitTestMasque.ClientOfferingDatagramFrames);
        var server = await UnitTestMasque.StartAsync(client, Token);

        var response = await UnitTestMasque.ConnectAsync(client, Token);

        Assert.AreEqual("200", response.Status);
        CollectionAssert.Contains(response.RegularFields, "capsule-protocol: ?1");
        Assert.IsFalse(response.Fin, "The stream stays open.");
        var request = server.Origin.Requests.Single();
        Assert.AreEqual("127.0.0.1", request.Host);
        Assert.AreEqual(5353, request.Port);
    }

    [TestMethod]
    public async Task Connect_Ipv6TargetWithEscapedColons_OpensAFlowToTheLiteral()
    {
        using var client = new Http3TestQuicClient(UnitTestMasque.ClientOfferingDatagramFrames);
        var server = await UnitTestMasque.StartAsync(client, Token);

        var response = await UnitTestMasque.ConnectAsync(client, Token, "/.well-known/masque/udp/2001%3Adb8%3A%3A42/443/");

        Assert.AreEqual("200", response.Status);
        Assert.AreEqual("2001:db8::42", server.Origin.Requests.Single().Host);
        Assert.AreEqual("[2001:db8::42]:443", (await WaitForEventAsync(server, MasqueTunnelEvent.Opened)).Target);
    }

    [TestMethod]
    public async Task Connect_ListenPathPrefix_ServesTheTemplatesUnderIt()
    {
        using var client = new Http3TestQuicClient(UnitTestMasque.ClientOfferingDatagramFrames);
        _ = await UnitTestMasque.StartAsync(client, Token, pathPrefix: "/p/");

        var response = await UnitTestMasque.ConnectAsync(client, Token, "/p" + UnitTestMasque.UdpPath);

        Assert.AreEqual("200", response.Status);
    }

    [TestMethod]
    public async Task Datagram_ContextIdZero_ReachesTheTargetAndItsReplyComesBackAsAQuicDatagram()
    {
        using var client = new Http3TestQuicClient(UnitTestMasque.ClientOfferingDatagramFrames);
        var server = await UnitTestMasque.StartAsync(client, Token);
        await UnitTestMasque.ConnectAsync(client, Token);
        var flow = server.Origin.Flows.Single();

        UnitTestMasque.SendDatagram(client, "00" + "00" + "AABBCC");
        await UnitTestMasque.UntilAsync(client, () => flow.SentDatagrams.Count == 1, Token);
        flow.DeliverFromOrigin(Convert.FromHexString("010203"));
        await UnitTestMasque.UntilAsync(client, () => UnitTestMasque.SentDatagramsHex(client).Count == 1, Token);

        CollectionAssert.AreEqual(Convert.FromHexString("AABBCC"), flow.SentDatagrams[0]);
        Assert.AreEqual("00" + "00" + "010203", UnitTestMasque.SentDatagramsHex(client)[0], "Quarter stream ID 0, context ID 0, the payload.");
    }

    [TestMethod]
    public async Task Capsule_DatagramCapsuleWithContextIdZero_ReachesTheTarget()
    {
        using var client = new Http3TestQuicClient(UnitTestMasque.ClientOfferingDatagramFrames);
        var server = await UnitTestMasque.StartAsync(client, Token);
        await UnitTestMasque.ConnectAsync(client, Token);
        var flow = server.Origin.Flows.Single();

        UnitTestMasque.SendDatagramCapsule(client, "00" + "DEADBEEF");
        await UnitTestMasque.UntilAsync(client, () => flow.SentDatagrams.Count == 1, Token);

        CollectionAssert.AreEqual(Convert.FromHexString("DEADBEEF"), flow.SentDatagrams[0]);
    }

    [TestMethod]
    public async Task Reply_ClientTakesNoQuicDatagrams_GoesAsADatagramCapsule()
    {
        using var client = new Http3TestQuicClient(UnitTestMasque.ClientRefusingDatagramFrames);
        var server = await UnitTestMasque.StartAsync(client, Token);
        await UnitTestMasque.ConnectAsync(client, Token);
        var flow = server.Origin.Flows.Single();

        flow.DeliverFromOrigin(Convert.FromHexString("0102"));
        await UnitTestMasque.UntilAsync(client, () => client.Response(0).Body.Count > 0, Token);

        Assert.IsEmpty(UnitTestMasque.SentDatagramsHex(client));
        Assert.AreEqual("00" + "03" + "00" + "0102", Convert.ToHexString([.. client.Response(0).Body]), "Capsule type 0, length 3, context ID 0, the payload.");
    }

    [TestMethod]
    public async Task Reply_TooLargeForTheClientsQuicDatagram_GoesAsADatagramCapsule()
    {
        using var client = new Http3TestQuicClient(UnitTestMasque.ClientOfferingDatagramFrames);
        var server = await UnitTestMasque.StartAsync(client, Token);
        await UnitTestMasque.ConnectAsync(client, Token);
        var flow = server.Origin.Flows.Single();

        flow.DeliverFromOrigin(new byte[2000]);
        await UnitTestMasque.UntilAsync(client, () => client.Response(0).Body.Count >= 2000, Token);

        Assert.IsEmpty(UnitTestMasque.SentDatagramsHex(client), "The client takes 1024-byte frames.");
        Assert.AreEqual("00" + "47D1" + "00", Convert.ToHexString([.. client.Response(0).Body.Take(4)]), "Capsule type 0, a two-byte length of 2001, context ID 0.");
    }

    [TestMethod]
    public async Task Reply_TooLargeForAnyCapsule_IsDroppedAndTheTunnelGoesOn()
    {
        using var client = new Http3TestQuicClient(UnitTestMasque.ClientRefusingDatagramFrames);
        var server = await UnitTestMasque.StartAsync(client, Token, limits: ExchangeLimits.Default with { MaxMessageBytes = 512 });
        await UnitTestMasque.ConnectAsync(client, Token);
        var flow = server.Origin.Flows.Single();

        flow.DeliverFromOrigin(new byte[600]);
        flow.DeliverFromOrigin(Convert.FromHexString("01"));
        await UnitTestMasque.UntilAsync(client, () => client.Response(0).Body.Count > 0, Token);
        client.Send(0, [], fin: true);
        var closed = await WaitForEventAsync(server, MasqueTunnelEvent.Closed);

        Assert.AreEqual(1, closed.DatagramsToClient, "The 601-byte HTTP Datagram fits no capsule under --max-message 512.");
        Assert.AreEqual("00" + "02" + "00" + "01", Convert.ToHexString([.. client.Response(0).Body]));
    }

    [TestMethod]
    public async Task Datagram_ContextIdOtherThanZeroOrCutShort_IsDropped()
    {
        using var client = new Http3TestQuicClient(UnitTestMasque.ClientOfferingDatagramFrames);
        var server = await UnitTestMasque.StartAsync(client, Token);
        await UnitTestMasque.ConnectAsync(client, Token);
        var flow = server.Origin.Flows.Single();

        UnitTestMasque.SendDatagram(client, "00" + "01" + "AA");
        UnitTestMasque.SendDatagramCapsule(client, "40" + "AA");
        UnitTestMasque.SendDatagramCapsule(client, string.Empty);
        UnitTestMasque.SendCapsule(client, "21", "00" + "BB");
        UnitTestMasque.SendDatagram(client, "00" + "00" + "CC");
        await UnitTestMasque.UntilAsync(client, () => flow.SentDatagrams.Count == 1, Token);

        Assert.AreEqual(1, flow.SentDatagrams.Count);
        CollectionAssert.AreEqual(new byte[] { 0xCC }, flow.SentDatagrams[0]);
    }

    [TestMethod]
    public async Task Capsule_PayloadLongerThanAnyUdpPayload_IsDropped()
    {
        using var client = new Http3TestQuicClient(UnitTestMasque.ClientOfferingDatagramFrames);
        var server = await UnitTestMasque.StartAsync(client, Token, exchangeToken: default);
        await UnitTestMasque.ConnectAsync(client, Token);
        var flow = server.Origin.Flows.Single();

        UnitTestMasque.SendLargeDatagramCapsule(client, MasqueUdpTunnel.MaximumUdpPayloadLength + 1);
        UnitTestMasque.SendDatagramCapsule(client, "00" + "01");
        await UnitTestMasque.AcknowledgeUntilAsync(client, () => flow.SentDatagrams.Count == 1, Token);

        CollectionAssert.AreEqual(new byte[] { 1 }, flow.SentDatagrams[0]);
    }

    [TestMethod]
    public async Task Stream_ClientEndsIt_ClosesTheFlowAndPublishesTheCounters()
    {
        using var client = new Http3TestQuicClient(UnitTestMasque.ClientOfferingDatagramFrames);
        var server = await UnitTestMasque.StartAsync(client, Token);
        await UnitTestMasque.ConnectAsync(client, Token);
        var flow = server.Origin.Flows.Single();
        UnitTestMasque.SendDatagram(client, "00" + "00" + "AABB");
        await UnitTestMasque.UntilAsync(client, () => flow.SentDatagrams.Count == 1, Token);
        flow.DeliverFromOrigin(Convert.FromHexString("010203"));
        await UnitTestMasque.UntilAsync(client, () => UnitTestMasque.SentDatagramsHex(client).Count == 1, Token);

        client.Send(0, [], fin: true);
        var closed = await WaitForEventAsync(server, MasqueTunnelEvent.Closed);
        await UnitTestMasque.AcknowledgeUntilAsync(client, () => client.StreamSent(0).Fin, Token);

        Assert.IsTrue(flow.Disposed);
        Assert.AreEqual(MasqueTunnelEvent.ConnectUdp, closed.TunnelKind);
        Assert.AreEqual("127.0.0.1:5353", closed.Target);
        Assert.AreEqual(1, closed.DatagramsFromClient);
        Assert.AreEqual(2, closed.BytesFromClient);
        Assert.AreEqual(1, closed.DatagramsToClient);
        Assert.AreEqual(3, closed.BytesToClient);
        Assert.AreEqual(1L, closed.ExchangeId);
    }

    [TestMethod]
    public async Task Stream_FlowThatFinishesDisposingLater_StillEndsTheStreamAfterTheClosedEvent()
    {
        using var client = new Http3TestQuicClient(UnitTestMasque.ClientOfferingDatagramFrames);
        var origin = new InMemoryUdpOriginConnector();
        var server = await UnitTestMasque.StartAsync(client, Token, new UnitTestYieldingUdpOriginConnector(origin));
        await UnitTestMasque.ConnectAsync(client, Token);

        client.Send(0, [], fin: true);
        _ = await WaitForEventAsync(server, MasqueTunnelEvent.Closed);
        await UnitTestMasque.UntilAsync(client, () => client.StreamSent(0).Fin, Token);

        Assert.IsTrue(origin.Flows.Single().Disposed);
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public async Task Relay_FlowThatFailsToSend_IsClosedAndTheTunnelIsReportedClosed(bool finishesDisposingLater)
    {
        using var client = new Http3TestQuicClient(UnitTestMasque.ClientOfferingDatagramFrames);
        var connector = new UnitTestThrowingUdpOriginConnector(finishesDisposingLater);
        var server = await UnitTestMasque.StartAsync(client, Token, connector);
        await UnitTestMasque.ConnectAsync(client, Token);

        UnitTestMasque.SendDatagram(client, "00" + "00" + "AA");
        var closed = await WaitForEventAsync(server, MasqueTunnelEvent.Closed);

        Assert.IsTrue(connector.Disposed);
        Assert.AreEqual(0, closed.DatagramsFromClient);
        Assert.IsTrue(server.Log.Notes.Any(note => note.Contains("The send failed", StringComparison.Ordinal)));
    }

    [TestMethod]
    public async Task Connect_ClientStopsTheStreamBeforeTheAnswerIsWritten_ClosesTheFlowAndPublishesNoTunnel()
    {
        using var client = new Http3TestQuicClient(UnitTestMasque.ClientOfferingDatagramFrames);
        var origin = new InMemoryUdpOriginConnector();
        var gated = new UnitTestGatedUdpOriginConnector(origin);
        var server = await UnitTestMasque.StartAsync(client, Token, gated);
        client.Send(0, UnitTestMasque.Connect(client));
        await UnitTestMasque.UntilAsync(client, () => gated.IsWaiting, Token);
        client.Flow.DeliverFromClient(client.Quic.SealOneRtt(new QuicStopSendingFrame(0, 0x10c)));
        await UnitTestMasque.UntilAsync(client, () => client.ResetCode(0) is not null, Token);

        gated.Release();
        while (origin.Flows.Count == 0 || !origin.Flows[0].Disposed)
        {
            await Task.Delay(1, Token);
        }

        Assert.IsEmpty(server.Tunnels);
    }

    [TestMethod]
    public async Task Stream_ClientResetsIt_ClosesTheFlow()
    {
        using var client = new Http3TestQuicClient(UnitTestMasque.ClientOfferingDatagramFrames);
        var server = await UnitTestMasque.StartAsync(client, Token);
        await UnitTestMasque.ConnectAsync(client, Token);

        client.Reset(0);
        _ = await WaitForEventAsync(server, MasqueTunnelEvent.Closed);

        Assert.IsTrue(server.Origin.Flows.Single().Disposed);
    }

    [TestMethod]
    public async Task Flow_IdleFor120Seconds_IsClosedWithTheStream()
    {
        using var client = new Http3TestQuicClient(UnitTestMasque.ClientOfferingDatagramFrames);
        var clock = new UnitTestTimerRecordingClock();
        var server = await UnitTestMasque.StartAsync(client, Token, clock: clock);
        await UnitTestMasque.ConnectAsync(client, Token);
        await UnitTestMasque.UntilAsync(client, () => clock.HasTimerSetFor(TimeSpan.FromSeconds(120)), Token);

        clock.Advance(TimeSpan.FromSeconds(120));
        _ = await WaitForEventAsync(server, MasqueTunnelEvent.Closed);
        await UnitTestMasque.AcknowledgeUntilAsync(client, () => client.StreamSent(0).Fin, Token);

        Assert.IsTrue(server.Origin.Flows.Single().Disposed);
    }

    [TestMethod]
    public async Task Flow_ActiveInTheMeantime_WaitsAFull120SecondsFromTheLastDatagram()
    {
        using var client = new Http3TestQuicClient(UnitTestMasque.ClientOfferingDatagramFrames);
        var clock = new UnitTestTimerRecordingClock();
        var server = await UnitTestMasque.StartAsync(client, Token, clock: clock);
        await UnitTestMasque.ConnectAsync(client, Token);
        var flow = server.Origin.Flows.Single();
        await UnitTestMasque.UntilAsync(client, () => clock.HasTimerSetFor(TimeSpan.FromSeconds(120)), Token);
        clock.Advance(TimeSpan.FromSeconds(100));
        UnitTestMasque.SendDatagram(client, "00" + "00" + "AA");
        await UnitTestMasque.UntilAsync(client, () => flow.SentDatagrams.Count == 1, Token);

        clock.Advance(TimeSpan.FromSeconds(20));
        await UnitTestMasque.UntilAsync(client, () => clock.HasTimerSetFor(TimeSpan.FromSeconds(100)), Token);
        Assert.IsFalse(flow.Disposed, "120 seconds since the start, 20 since the last datagram.");
        clock.Advance(TimeSpan.FromSeconds(100));
        _ = await WaitForEventAsync(server, MasqueTunnelEvent.Closed);

        Assert.IsTrue(flow.Disposed);
    }

    [TestMethod]
    public async Task Exchange_Cancelled_ClosesTheTunnel()
    {
        using var client = new Http3TestQuicClient(UnitTestMasque.ClientOfferingDatagramFrames);
        using var exchange = new CancellationTokenSource();
        var server = await UnitTestMasque.StartAsync(client, Token, exchangeToken: exchange.Token);
        await UnitTestMasque.ConnectAsync(client, Token);

        await exchange.CancelAsync();
        _ = await WaitForEventAsync(server, MasqueTunnelEvent.Closed);

        Assert.IsTrue(server.Origin.Flows.Single().Disposed);
    }

    [TestMethod]
    public async Task Events_OpenedThenClosed_AreMasqueTunnelEvents()
    {
        using var client = new Http3TestQuicClient(UnitTestMasque.ClientOfferingDatagramFrames);
        var server = await UnitTestMasque.StartAsync(client, Token);
        await UnitTestMasque.ConnectAsync(client, Token);
        client.Send(0, [], fin: true);
        _ = await WaitForEventAsync(server, MasqueTunnelEvent.Closed);

        var states = server.Tunnels.Select(tunnel => tunnel.State).ToArray();

        CollectionAssert.AreEqual(new[] { MasqueTunnelEvent.Opened, MasqueTunnelEvent.Closed }, states);
        Assert.AreEqual("masque", server.Tunnels[0].Scheme);
        Assert.AreEqual(0, server.Tunnels[0].DatagramsFromClient);
    }

    [TestMethod]
    public async Task ServeStreamWithoutSession_IsNeverNeeded_CompletesAtOnce()
    {
        var handler = new MasqueConnectUdpHandler(null!, new InMemoryUdpOriginConnector(), null!);

        await handler.ServeStreamWithoutSessionAsync(null!, Token);

        Assert.AreEqual("connect-udp", handler.Protocol);
        Assert.IsNull(handler.BidirectionalStreamSignal);
        Assert.IsNull(handler.UnidirectionalStreamType);
        await Assert.ThrowsExactlyAsync<ArgumentNullException>(() => handler.ServeSessionAsync(null!, Token));
    }

    private async Task<MasqueTunnelEvent> WaitForEventAsync(MasqueTestServer server, string state)
    {
        using var patience = CancellationTokenSource.CreateLinkedTokenSource(Token);
        patience.CancelAfter(TimeSpan.FromSeconds(30));
        while (server.Tunnels.FirstOrDefault(tunnel => tunnel.State == state) is not { } found)
        {
            await Task.Delay(1, patience.Token);
        }

        return server.Tunnels.First(tunnel => tunnel.State == state);
    }
}
