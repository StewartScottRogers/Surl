using Surl.Http3;
using Surl.Protocol.Abstractions;

namespace Surl.Extended.Protocol.Masque;

/// <summary>The fault rules of ADR-0216 decision 6 item 4 with scheme <c>masque</c>, over an in-memory HTTP/3 client.</summary>
[TestClass]
public sealed class MasqueFaultTests
{
    public TestContext TestContext { get; set; } = null!;

    private CancellationToken Token => TestContext.CancellationToken;

    private static FaultRule ConnectRule(string id, FaultKind kind) => new(id, kind) { Scheme = "masque", Stage = FaultStage.Command, Command = "CONNECT" };

    private static FaultRule DatagramRule(string id, FaultKind kind, string command) => new(id, kind) { Scheme = "masque", Stage = FaultStage.Command, Command = command };

    private static List<FaultAppliedEvent> Applied(MasqueTestServer server) => [.. server.Events.Events.OfType<FaultAppliedEvent>()];

    [TestMethod]
    public async Task Connect_ErrorRuleWithStatusAndText_AnswersItWithTheTextAndOpensNoFlow()
    {
        using var client = new Http3TestQuicClient(UnitTestMasque.ClientOfferingDatagramFrames);
        var rule = ConnectRule("f1", FaultKind.Error) with { Reply = "503 try later", Path = UnitTestMasque.UdpPath };
        var server = await UnitTestMasque.StartAsync(client, Token, faults: new ScriptedFaultPlan(rule));

        client.Send(0, UnitTestMasque.Connect(client), fin: true);
        await UnitTestMasque.UntilAsync(client, () => client.Response(0).Fin && server.Tunnels.Count > 0 && Applied(server).Count > 0, Token);

        var response = client.Response(0);
        Assert.AreEqual("503", response.Status);
        Assert.AreEqual("try later", response.BodyText);
        Assert.IsEmpty(server.Origin.Requests);
        Assert.AreEqual(MasqueTunnelEvent.Refused, server.Tunnels.Single().State);
        var applied = Applied(server).Single();
        Assert.AreEqual((FaultKind.Error, FaultStage.Command, UnitTestMasque.UdpPath), (applied.Kind, applied.Stage, applied.Target));
    }

    [TestMethod]
    [DataRow("500")]
    [DataRow("429 ")]
    public async Task Connect_ErrorRuleWithStatusOnly_AnswersItWithNoBody(string reply)
    {
        using var client = new Http3TestQuicClient(UnitTestMasque.ClientOfferingDatagramFrames);
        var server = await UnitTestMasque.StartAsync(client, Token, faults: new ScriptedFaultPlan(ConnectRule("f1", FaultKind.Error) with { Reply = reply }));

        client.Send(0, UnitTestMasque.Connect(client), fin: true);
        await UnitTestMasque.UntilAsync(client, () => client.Response(0).Fin && server.Tunnels.Count > 0, Token);

        Assert.AreEqual(reply.Trim(), client.Response(0).Status);
        Assert.IsEmpty(client.Response(0).Body);
        Assert.IsEmpty(server.Origin.Requests);
    }

    [TestMethod]
    [DataRow(null)]
    [DataRow("200")]
    [DataRow("50")]
    [DataRow("5x0")]
    [DataRow("399")]
    [DataRow("600 x")]
    public async Task Connect_ErrorRuleWithoutAUsableReply_IsNotAppliedAndTheTunnelOpens(string? reply)
    {
        using var client = new Http3TestQuicClient(UnitTestMasque.ClientOfferingDatagramFrames);
        var server = await UnitTestMasque.StartAsync(client, Token, faults: new ScriptedFaultPlan(ConnectRule("f7", FaultKind.Error) with { Reply = reply }));

        var response = await UnitTestMasque.ConnectAsync(client, Token);

        Assert.AreEqual("200", response.Status);
        Assert.IsEmpty(Applied(server));
        Assert.IsTrue(server.Log.Notes.Any(note => note.Contains("f7") && note.Contains("not a status 400 to 599", StringComparison.Ordinal)));
    }

    [TestMethod]
    public async Task Connect_OutOfSpaceRule_IsNotAppliedAndTheTunnelOpens()
    {
        using var client = new Http3TestQuicClient(UnitTestMasque.ClientOfferingDatagramFrames);
        var server = await UnitTestMasque.StartAsync(client, Token, faults: new ScriptedFaultPlan(ConnectRule("f2", FaultKind.OutOfSpace)));

        var response = await UnitTestMasque.ConnectAsync(client, Token);

        Assert.AreEqual("200", response.Status);
        Assert.IsTrue(server.Log.Notes.Any(note => note.Contains("OutOfSpace rule is not applied at a CONNECT", StringComparison.Ordinal)));
    }

    [TestMethod]
    public async Task Connect_RuleForAnotherPath_LeavesTheTunnelAlone()
    {
        using var client = new Http3TestQuicClient(UnitTestMasque.ClientOfferingDatagramFrames);
        var rule = ConnectRule("f1", FaultKind.Error) with { Reply = "503", Path = "/.well-known/masque/udp/10.0.0.1/53/" };
        _ = await UnitTestMasque.StartAsync(client, Token, faults: new ScriptedFaultPlan(rule));

        var response = await UnitTestMasque.ConnectAsync(client, Token);

        Assert.AreEqual("200", response.Status);
    }

    [TestMethod]
    public async Task Connect_RefuseLoginRule_Answers407OpensNoFlowAndNamesTheAccount()
    {
        using var client = new Http3TestQuicClient(UnitTestMasque.ClientOfferingDatagramFrames);
        var rule = new FaultRule("f3", FaultKind.RefuseLogin) { Account = "user" };
        var server = await UnitTestMasque.StartAsync(client, Token, authenticationPolicy: new UnitTestScriptedAuthentication(), faults: new ScriptedFaultPlan(rule));

        var response = await UnitTestMasque.ConnectAsync(client, Token, extra: ("proxy-authorization", UnitTestScriptedAuthentication.GoodAuthorization));
        await UnitTestMasque.UntilAsync(client, () => server.Tunnels.Count > 0 && Applied(server).Count > 0, Token);

        Assert.AreEqual("407", response.Status);
        Assert.IsEmpty(server.Origin.Requests);
        Assert.AreEqual(MasqueTunnelEvent.Refused, server.Tunnels.Single().State);
        var applied = Applied(server).Single();
        Assert.AreEqual((FaultKind.RefuseLogin, FaultStage.Login, "user"), (applied.Kind, applied.Stage, applied.Target));
    }

    [TestMethod]
    public async Task Connect_RefuseLoginRuleForAnotherAccount_LetsTheLoginThrough()
    {
        using var client = new Http3TestQuicClient(UnitTestMasque.ClientOfferingDatagramFrames);
        var rule = new FaultRule("f3", FaultKind.RefuseLogin) { Account = "other" };
        _ = await UnitTestMasque.StartAsync(client, Token, authenticationPolicy: new UnitTestScriptedAuthentication(), faults: new ScriptedFaultPlan(rule));

        var response = await UnitTestMasque.ConnectAsync(client, Token, extra: ("proxy-authorization", UnitTestScriptedAuthentication.GoodAuthorization));

        Assert.AreEqual("200", response.Status);
    }

    [TestMethod]
    public async Task Connect_ErrorRuleWithNoStage_IsNotTakenForARefusedLoginAndAnswersAtTheCommand()
    {
        using var client = new Http3TestQuicClient(UnitTestMasque.ClientOfferingDatagramFrames);
        var rule = new FaultRule("f1", FaultKind.Error) { Reply = "503" };
        var server = await UnitTestMasque.StartAsync(client, Token, faults: new ScriptedFaultPlan(rule));

        var response = await UnitTestMasque.ConnectAsync(client, Token);

        Assert.AreEqual("503", response.Status);
        Assert.AreEqual(FaultStage.Command, Applied(server).Single().Stage);
    }

    [TestMethod]
    public async Task Connect_PlanThatDecidesAfterAYield_IsJudgedTheSame()
    {
        using var client = new Http3TestQuicClient(UnitTestMasque.ClientOfferingDatagramFrames);
        var rule = new FaultRule("f3", FaultKind.RefuseLogin);
        var server = await UnitTestMasque.StartAsync(client, Token, faults: new UnitTestYieldingFaultPlan(new ScriptedFaultPlan(rule)));

        var response = await UnitTestMasque.ConnectAsync(client, Token);

        Assert.AreEqual("407", response.Status);
        Assert.AreEqual(FaultKind.RefuseLogin, Applied(server).Single().Kind);
    }

    [TestMethod]
    public async Task Connect_DropRule_ResetsTheRequestStreamRejectedAndAnswersNothing()
    {
        using var client = new Http3TestQuicClient(UnitTestMasque.ClientOfferingDatagramFrames);
        var server = await UnitTestMasque.StartAsync(client, Token, faults: new ScriptedFaultPlan(ConnectRule("f4", FaultKind.Drop)));

        client.Send(0, UnitTestMasque.Connect(client));
        await UnitTestMasque.UntilAsync(client, () => client.ResetCode(0) is not null && Applied(server).Count > 0 && server.Tunnels.Count > 0, Token);

        Assert.AreEqual((ulong)Http3ErrorCode.RequestRejected, client.ResetCode(0));
        Assert.IsEmpty(client.StreamSent(0).Data);
        Assert.IsEmpty(server.Origin.Requests);
        Assert.AreEqual(FaultKind.Drop, Applied(server).Single().Kind);
        Assert.AreEqual(MasqueTunnelEvent.Refused, server.Tunnels.Single().State);
    }

    [TestMethod]
    public async Task Connect_DelayRule_HoldsTheAnswerOnTheInjectedClockThenOpensTheTunnel()
    {
        using var client = new Http3TestQuicClient(UnitTestMasque.ClientOfferingDatagramFrames);
        var clock = new UnitTestTimerRecordingClock();
        var server = await UnitTestMasque.StartAsync(client, Token, clock: clock, faults: new ScriptedFaultPlan(ConnectRule("f5", FaultKind.Delay) with { DelayMilliseconds = 5000 }));

        client.Send(0, UnitTestMasque.Connect(client));
        await UnitTestMasque.UntilAsync(client, () => clock.HasTimerSetFor(TimeSpan.FromSeconds(5)), Token);
        Assert.IsEmpty(client.StreamSent(0).Data, "The answer is held.");
        Assert.IsEmpty(server.Origin.Requests);

        clock.Advance(TimeSpan.FromSeconds(5));
        await UnitTestMasque.UntilAsync(client, () => client.StreamSent(0).Data.Length > 0, Token);

        Assert.AreEqual("200", client.Response(0).Status);
        Assert.AreEqual(FaultKind.Delay, Applied(server).Single().Kind);
    }

    [TestMethod]
    public async Task ConnectIp_ErrorRule_AnswersTheChosenStatusAndRefusesTheTunnel()
    {
        using var client = new Http3TestQuicClient(UnitTestMasque.ClientOfferingDatagramFrames);
        var server = await UnitTestMasque.StartAsync(client, Token, faults: new ScriptedFaultPlan(ConnectRule("f1", FaultKind.Error) with { Reply = "502 no route" }));

        client.Send(0, UnitTestMasque.Connect(client, UnitTestMasque.IpPath, "connect-ip"), fin: true);
        await UnitTestMasque.UntilAsync(client, () => client.Response(0).Fin && server.Tunnels.Count > 0, Token);

        Assert.AreEqual("502", client.Response(0).Status);
        Assert.AreEqual(MasqueTunnelEvent.ConnectIp, server.Tunnels.Single().TunnelKind);
        Assert.AreEqual(MasqueTunnelEvent.Refused, server.Tunnels.Single().State);
    }

    [TestMethod]
    public async Task Datagram_DropRuleOnReceive_DiscardsEachDatagramFromTheClientAndPublishesIt()
    {
        using var client = new Http3TestQuicClient(UnitTestMasque.ClientOfferingDatagramFrames);
        var server = await UnitTestMasque.StartAsync(client, Token, faults: new ScriptedFaultPlan(DatagramRule("f4", FaultKind.Drop, "receive")));
        await UnitTestMasque.ConnectAsync(client, Token);
        var flow = server.Origin.Flows.Single();

        UnitTestMasque.SendDatagram(client, "00" + "00" + "AA");
        UnitTestMasque.SendDatagramCapsule(client, "00" + "BB");
        await UnitTestMasque.UntilAsync(client, () => Applied(server).Count == 2, Token);

        Assert.IsEmpty(flow.SentDatagrams);
        Assert.IsTrue(Applied(server).All(applied => applied.Kind == FaultKind.Drop));
    }

    [TestMethod]
    public async Task Datagram_DropRuleOnSend_DiscardsEachReplyToTheClient()
    {
        using var client = new Http3TestQuicClient(UnitTestMasque.ClientOfferingDatagramFrames);
        var server = await UnitTestMasque.StartAsync(client, Token, faults: new ScriptedFaultPlan(DatagramRule("f4", FaultKind.Drop, "send")));
        await UnitTestMasque.ConnectAsync(client, Token);

        server.Origin.Flows.Single().DeliverFromOrigin(Convert.FromHexString("010203"));
        await UnitTestMasque.UntilAsync(client, () => Applied(server).Count == 1, Token);

        Assert.IsEmpty(UnitTestMasque.SentDatagramsHex(client));
    }

    [TestMethod]
    public async Task Datagram_DelayRuleOnReceive_HoldsTheDatagramOnTheInjectedClock()
    {
        using var client = new Http3TestQuicClient(UnitTestMasque.ClientOfferingDatagramFrames);
        var clock = new UnitTestTimerRecordingClock();
        var server = await UnitTestMasque.StartAsync(client, Token, clock: clock, faults: new ScriptedFaultPlan(DatagramRule("f5", FaultKind.Delay, "receive") with { DelayMilliseconds = 2000 }));
        await UnitTestMasque.ConnectAsync(client, Token);
        var flow = server.Origin.Flows.Single();

        UnitTestMasque.SendDatagram(client, "00" + "00" + "AA");
        await UnitTestMasque.UntilAsync(client, () => clock.HasTimerSetFor(TimeSpan.FromSeconds(2)), Token);
        Assert.IsEmpty(flow.SentDatagrams, "The datagram is held.");

        clock.Advance(TimeSpan.FromSeconds(2));
        await UnitTestMasque.UntilAsync(client, () => flow.SentDatagrams.Count == 1, Token);

        CollectionAssert.AreEqual(Convert.FromHexString("AA"), flow.SentDatagrams[0]);
    }

    [TestMethod]
    public async Task Stream_OtherCapsules_AreNeverAskedAboutAndReadsAndWritesPassThrough()
    {
        var inner = new UnitTestMasqueTunnelStream();
        var plan = new ScriptedFaultPlan();
        var stream = new MasqueFaultingTunnelStream(inner, NewContext(plan), "/p", null);
        inner.QueueCapsule(0x99, [1]);
        inner.QueueCapsule(0x00, [0, 1]);
        inner.EndCapsules();

        var other = await stream.ReadCapsuleAsync(Token);
        var datagram = await stream.ReadCapsuleAsync(Token);
        var ended = await stream.ReadCapsuleAsync(Token);
        await stream.WriteCapsuleAsync(new Http3Capsule(0x77, [2]), Token);

        Assert.AreEqual(0x99UL, other!.Type);
        Assert.AreEqual(0x00UL, datagram!.Type);
        Assert.IsNull(ended);
        Assert.AreEqual(0x77UL, inner.WrittenCapsules.Single().Type);
        Assert.AreEqual(1, plan.Points.Count, "Only the DATAGRAM capsule was asked about.");
        Assert.AreEqual("receive", plan.Points[0].Command);
    }

    [TestMethod]
    public async Task Stream_DatagramsAndSends_AreRelayedWhenNoRuleMatchesAndEndWithTheSession()
    {
        var inner = new UnitTestMasqueTunnelStream();
        var stream = new MasqueFaultingTunnelStream(inner, NewContext(new ScriptedFaultPlan()), "/p", "user");
        inner.QueueDatagram([0, 5]);
        inner.EndDatagrams();

        var first = await stream.ReceiveDatagramAsync(Token);
        var ended = await stream.ReceiveDatagramAsync(Token);
        var sent = await stream.SendHttpDatagramAsync(new byte[] { 0, 6 }, Token);
        inner.Accepts = false;
        var refused = await stream.SendHttpDatagramAsync(new byte[] { 0, 7 }, Token);

        CollectionAssert.AreEqual(new byte[] { 0, 5 }, first);
        Assert.IsNull(ended);
        Assert.IsTrue(sent);
        Assert.IsFalse(refused, "What the session could not send is reported as not sent.");
    }

    [TestMethod]
    public async Task Stream_DelayRuleWithNoConnectionToWatch_HoldsTheDatagramUntilTheTokenEndsIt()
    {
        var inner = new UnitTestMasqueTunnelStream();
        var rule = DatagramRule("f5", FaultKind.Delay, "receive") with { DelayMilliseconds = 60_000 };
        var stream = new MasqueFaultingTunnelStream(inner, NewContext(new ScriptedFaultPlan(rule)), "/p", null);
        inner.QueueDatagram([0, 5]);
        using var ended = CancellationTokenSource.CreateLinkedTokenSource(Token);

        var receiving = stream.ReceiveDatagramAsync(ended.Token).AsTask();
        Assert.IsFalse(receiving.IsCompleted, "The datagram is held.");
        await ended.CancelAsync();

        await Assert.ThrowsAsync<OperationCanceledException>(() => receiving);
    }

    [TestMethod]
    public async Task Stream_SendHoldWhileACapsuleIsBeingRead_WatchesTheConnectionOnceTheReadReturns()
    {
        var inner = new UnitTestMasqueTunnelStream();
        var rule = DatagramRule("f5", FaultKind.Delay, "send") with { DelayMilliseconds = 60_000 };
        var clock = new UnitTestTimerRecordingClock();
        var connection = new InMemoryConnection([], peerHalfClosesWhenExhausted: false);
        var stream = new MasqueFaultingTunnelStream(inner, NewContext(new ScriptedFaultPlan(rule), clock), "/p", null, upgradedConnection: connection);
        var reading = stream.ReadCapsuleAsync(Token);
        var sending = stream.SendHttpDatagramAsync(new byte[] { 0, 6 }, Token).AsTask();

        connection.Abort();
        Assert.IsFalse(sending.IsCompleted, "The outstanding read is what notices the client leaving.");
        inner.QueueCapsule(0x99, [1]);
        await reading;

        await Assert.ThrowsAsync<OperationCanceledException>(() => sending.WaitAsync(TimeSpan.FromSeconds(15), Token));
        Assert.IsEmpty(inner.Sent);
    }

    [TestMethod]
    public async Task Stream_ReadStartedDuringASendHold_EndsTheWatchAndLeavesTheHoldInPlace()
    {
        var inner = new UnitTestMasqueTunnelStream();
        var rule = DatagramRule("f5", FaultKind.Delay, "send") with { DelayMilliseconds = 60_000 };
        var clock = new UnitTestTimerRecordingClock();
        var connection = new InMemoryConnection([], peerHalfClosesWhenExhausted: false);
        var stream = new MasqueFaultingTunnelStream(inner, NewContext(new ScriptedFaultPlan(rule), clock), "/p", null, upgradedConnection: connection);
        var sending = stream.SendHttpDatagramAsync(new byte[] { 0, 6 }, Token).AsTask();
        inner.QueueCapsule(0x99, [1]);

        var capsule = await stream.ReadCapsuleAsync(Token).WaitAsync(TimeSpan.FromSeconds(15), Token);
        Assert.IsFalse(sending.IsCompleted, "The datagram is still held.");
        clock.Advance(TimeSpan.FromSeconds(60));

        Assert.AreEqual(0x99UL, capsule!.Type);
        Assert.IsTrue(await sending.WaitAsync(TimeSpan.FromSeconds(15), Token));
    }

    [TestMethod]
    public async Task Stream_OneOfTwoSendHoldsEnds_TheConnectionIsStillWatchedForTheOther()
    {
        var inner = new UnitTestMasqueTunnelStream();
        var rule = DatagramRule("f5", FaultKind.Delay, "send") with { DelayMilliseconds = 60_000 };
        var clock = new UnitTestTimerRecordingClock();
        var connection = new InMemoryConnection([], peerHalfClosesWhenExhausted: false);
        var stream = new MasqueFaultingTunnelStream(inner, NewContext(new ScriptedFaultPlan(rule), clock), "/p", null, upgradedConnection: connection);
        var first = stream.SendHttpDatagramAsync(new byte[] { 0, 6 }, Token).AsTask();
        clock.Advance(TimeSpan.FromSeconds(30));
        var second = stream.SendHttpDatagramAsync(new byte[] { 0, 7 }, Token).AsTask();

        clock.Advance(TimeSpan.FromSeconds(30));
        Assert.IsTrue(await first.WaitAsync(TimeSpan.FromSeconds(15), Token));
        connection.Abort();

        await Assert.ThrowsAsync<OperationCanceledException>(() => second.WaitAsync(TimeSpan.FromSeconds(15), Token));
    }
    [TestMethod]
    public async Task Stream_ReadWhileTheWatchIsStillEnding_WaitsForItToLetGoOfTheConnection()
    {
        var inner = new UnitTestMasqueTunnelStream();
        var rule = DatagramRule("f5", FaultKind.Delay, "send") with { DelayMilliseconds = 60_000 };
        var clock = new UnitTestTimerRecordingClock();
        var connection = new UnitTestSlowUnwindingWatchConnection();
        var stream = new MasqueFaultingTunnelStream(inner, NewContext(new ScriptedFaultPlan(rule), clock), "/p", null, upgradedConnection: connection);
        var sending = stream.SendHttpDatagramAsync(new byte[] { 0, 6 }, Token).AsTask();
        await connection.WatchStarted.WaitAsync(Token);
        inner.QueueCapsule(0x99, [1]);

        var reading = stream.ReadCapsuleAsync(Token);
        Assert.IsFalse(reading.IsCompleted, "The watch still holds the connection.");
        connection.Unwind.Release();
        var capsule = await reading.WaitAsync(TimeSpan.FromSeconds(15), Token);

        Assert.AreEqual(0x99UL, capsule!.Type);
        await connection.WatchStarted.WaitAsync(Token);
        connection.Unwind.Release();
        clock.Advance(TimeSpan.FromSeconds(60));
        Assert.IsTrue(await sending.WaitAsync(TimeSpan.FromSeconds(15), Token));
    }

    [TestMethod]
    public async Task Stream_SendHoldWhileAnEarlierWatchIsStillEnding_WatchesOnlyOnceItHasEnded()
    {
        var inner = new UnitTestMasqueTunnelStream();
        var rule = DatagramRule("f5", FaultKind.Delay, "send") with { DelayMilliseconds = 60_000 };
        var clock = new UnitTestTimerRecordingClock();
        var connection = new UnitTestSlowUnwindingWatchConnection();
        var stream = new MasqueFaultingTunnelStream(inner, NewContext(new ScriptedFaultPlan(rule), clock), "/p", null, upgradedConnection: connection);
        var first = stream.SendHttpDatagramAsync(new byte[] { 0, 6 }, Token).AsTask();
        clock.Advance(TimeSpan.FromSeconds(60));
        Assert.IsTrue(await first.WaitAsync(TimeSpan.FromSeconds(15), Token));

        var second = stream.SendHttpDatagramAsync(new byte[] { 0, 7 }, Token).AsTask();
        Assert.AreEqual(1, connection.WatchCount, "The first watch has not ended.");
        connection.Unwind.Release();
        await connection.WatchStarted.WaitAsync(Token);
        await connection.WatchStarted.WaitAsync(Token);

        Assert.AreEqual(2, connection.WatchCount);
        connection.Unwind.Release();
        clock.Advance(TimeSpan.FromSeconds(60));
        Assert.IsTrue(await second.WaitAsync(TimeSpan.FromSeconds(15), Token));
    }
    private static ExchangeContext NewContext(IFaultPlan plan, TimeProvider? clock = null) =>
        new(
            1,
            new ListenUrl("masque", "127.0.0.1", 18050).WithBoundPort(18050),
            new System.Net.IPEndPoint(System.Net.IPAddress.Loopback, 18050),
            new System.Net.IPEndPoint(System.Net.IPAddress.Loopback, 50000),
            new RecordingExchangeLog(),
            clock ?? TimeProvider.System,
            CancellationToken.None)
        {
            Faults = plan,
            Events = new RecordingSurlEventPublisher(),
        };
}
