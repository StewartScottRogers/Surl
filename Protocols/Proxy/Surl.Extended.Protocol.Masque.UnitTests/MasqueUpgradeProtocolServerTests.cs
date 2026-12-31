using System.Net;
using System.Text;
using Surl.HttpMessage;
using Surl.Protocol.Abstractions;

namespace Surl.Extended.Protocol.Masque;

/// <summary>
/// The MASQUE proxy over TCP with an HTTP/1.1 Upgrade (RFC 9298 section 3.3, RFC 9484 section 4, RFC 9297 section 3.2), over
/// scripted in-memory connections: the requests are written from the RFCs' own examples, and the tunnels are the ones the
/// HTTP/3 path runs.
/// </summary>
[TestClass]
public sealed class MasqueUpgradeProtocolServerTests
{
    private const string UdpPath = "/.well-known/masque/udp/127.0.0.1/5353/";
    private const string IpPath = "/.well-known/masque/ip/*/*/";

    public TestContext TestContext { get; set; } = null!;

    private CancellationToken Token => TestContext.CancellationToken;

    private static string UpgradeRequest(string path, string protocol = "connect-udp", string method = "GET", string extra = "", string connection = "Upgrade") =>
        $"{method} {path} HTTP/1.1\r\nHost: 127.0.0.1:18050\r\nConnection: {connection}\r\nUpgrade: {protocol}\r\nCapsule-Protocol: ?1\r\n{extra}\r\n";

    private static byte[] Capsule(byte type, string valueHex)
    {
        var value = Convert.FromHexString(valueHex);
        return [type, (byte)value.Length, .. value];
    }

    private static string Text(InMemoryConnection connection) => Encoding.Latin1.GetString(connection.WrittenBytes);

    private sealed record Run(InMemoryConnection Connection, MasqueTestServer Server, Task Serving, CancellationTokenSource Cancel);

    private Run Start(
        IEnumerable<byte[]> inbound,
        bool peerHalfCloses = true,
        IAuthenticationPolicy? policy = null,
        IFaultPlan? faults = null,
        InMemoryUdpOriginConnector? origin = null,
        MasqueIpSettings? ipSettings = null,
        TimeProvider? clock = null)
    {
        var cancel = CancellationTokenSource.CreateLinkedTokenSource(Token);
        var log = new RecordingExchangeLog();
        var events = new RecordingSurlEventPublisher();
        var time = new ManualTimeProvider(new DateTimeOffset(2026, 12, 17, 12, 0, 0, TimeSpan.Zero));
        origin ??= new InMemoryUdpOriginConnector();
        var connection = new InMemoryConnection([.. inbound.Select(bytes => (ReadOnlyMemory<byte>)bytes)], peerHalfClosesWhenExhausted: peerHalfCloses);
        var context = new ExchangeContext(
            1,
            new ListenUrl("masque", "127.0.0.1", 18050).WithBoundPort(18050),
            new IPEndPoint(IPAddress.Loopback, 18050),
            new IPEndPoint(IPAddress.Loopback, 50000),
            log,
            clock ?? TimeProvider.System,
            cancel.Token)
        {
            Events = events,
            Faults = faults ?? EmptyFaultPlan.Instance,
        };
        var server = new MasqueUpgradeProtocolServer(policy ?? new AnonymousAuthenticationPolicy(), origin, ipSettings);
        return new Run(connection, new MasqueTestServer(log, events, time, origin), server.ServeAsync(connection, context), cancel);
    }

    private static byte[] Bytes(string text) => Encoding.Latin1.GetBytes(text);

    [TestMethod]
    public async Task ConnectUdp_UpgradeRequest_IsAnswered101AndRelaysADatagramCapsuleToTheTarget()
    {
        var run = Start([Bytes(UpgradeRequest(UdpPath)), Capsule(0x00, "00AABBCC")]);

        await run.Serving;

        var answer = Text(run.Connection);
        Assert.StartsWith("HTTP/1.1 101 Switching Protocols\r\n", answer);
        StringAssert.Contains(answer, "upgrade: connect-udp\r\n");
        StringAssert.Contains(answer, "connection: Upgrade\r\n");
        StringAssert.Contains(answer, "capsule-protocol: ?1\r\n");
        var flow = run.Server.Origin.Flows.Single();
        CollectionAssert.AreEqual(Convert.FromHexString("AABBCC"), flow.SentDatagrams.Single());
        Assert.IsTrue(flow.Disposed);
        Assert.AreEqual("127.0.0.1", run.Server.Origin.Requests.Single().Host);
        Assert.AreEqual(5353, run.Server.Origin.Requests.Single().Port);
        CollectionAssert.AreEqual(
            new[] { MasqueTunnelEvent.Opened, MasqueTunnelEvent.Closed },
            run.Server.Tunnels.Select(tunnel => tunnel.State).ToArray());
        Assert.IsTrue(run.Server.Tunnels.All(tunnel => tunnel.TunnelKind == MasqueTunnelEvent.ConnectUdp));
        Assert.AreEqual("127.0.0.1:5353", run.Server.Tunnels[0].Target);
        Assert.AreEqual(1, run.Server.Tunnels[1].DatagramsFromClient);
        Assert.AreEqual(3, run.Server.Tunnels[1].BytesFromClient);
    }

    [TestMethod]
    public async Task ConnectUdp_CapsuleBytesInTheSameChunkAsTheHead_AreRelayedToo()
    {
        var run = Start([[.. Bytes(UpgradeRequest(UdpPath)), .. Capsule(0x00, "00DD")]]);

        await run.Serving;

        CollectionAssert.AreEqual(Convert.FromHexString("DD"), run.Server.Origin.Flows.Single().SentDatagrams.Single());
    }

    [TestMethod]
    public async Task ConnectUdp_ReplyFromTheTarget_ComesBackAsADatagramCapsule()
    {
        var run = Start([Bytes(UpgradeRequest(UdpPath))], peerHalfCloses: false);
        await UntilAsync(() => run.Server.Origin.Flows.Count == 1 && Text(run.Connection).Contains("101", StringComparison.Ordinal));
        await UntilAsync(() => run.Server.Tunnels.Count == 1);

        run.Server.Origin.Flows[0].DeliverFromOrigin(Convert.FromHexString("010203"));
        await UntilAsync(() => run.Connection.WrittenBytes.Length > 0 && run.Connection.WrittenBytes.AsSpan().IndexOf(Capsule(0x00, "00010203")) >= 0);
        await run.Cancel.CancelAsync();
        await run.Serving;

        Assert.AreEqual(1, run.Server.Tunnels.Last().DatagramsToClient);
        Assert.AreEqual(MasqueTunnelEvent.Closed, run.Server.Tunnels.Last().State);
    }

    [TestMethod]
    public async Task ConnectUdp_AbsoluteFormTarget_IsServedAsItsPath()
    {
        var run = Start([Bytes(UpgradeRequest("https://127.0.0.1:18050" + UdpPath)), Capsule(0x00, "00EE")]);

        await run.Serving;

        StringAssert.Contains(Text(run.Connection), "101 Switching Protocols");
        CollectionAssert.AreEqual(Convert.FromHexString("EE"), run.Server.Origin.Flows.Single().SentDatagrams.Single());
    }

    [TestMethod]
    public async Task Connect_AbsoluteFormTargetWithNoPath_IsTheRootAndNotFound()
    {
        var run = Start([Bytes(UpgradeRequest("https://127.0.0.1:18050"))]);

        await run.Serving;

        Assert.StartsWith("HTTP/1.1 404 ", Text(run.Connection));
    }

    [TestMethod]
    public async Task ConnectUdp_UpgradeAndConnectionTokensInAnyCase_AreAccepted()
    {
        var run = Start([Bytes(UpgradeRequest(UdpPath, "HTTP/2.0, Connect-UDP", connection: "keep-alive, UPGRADE"))]);

        await run.Serving;

        StringAssert.Contains(Text(run.Connection), "upgrade: connect-udp\r\n");
    }

    [TestMethod]
    public async Task ConnectUdp_TargetTheRuleRefuses_IsAnswered403WithProxyStatusAndOpensNoTunnel()
    {
        var run = Start(
            [Bytes(UpgradeRequest(UdpPath))],
            origin: new InMemoryUdpOriginConnector().Refuse("127.0.0.1", 5353, OriginConnectionFailure.NotAllowed));

        await run.Serving;

        var answer = Text(run.Connection);
        Assert.StartsWith("HTTP/1.1 403 Forbidden\r\n", answer);
        StringAssert.Contains(answer, "proxy-status: surl; error=destination_ip_prohibited\r\n");
        StringAssert.Contains(answer, "connection: close\r\n");
        StringAssert.Contains(answer, "content-length: 0\r\n");
        Assert.AreEqual(MasqueTunnelEvent.Refused, run.Server.Tunnels.Single().State);
    }

    [TestMethod]
    [DataRow("/.well-known/masque/udp/127.0.0.1/5353/x/", "404")]
    [DataRow("/other", "404")]
    [DataRow("/.well-known/masque/udp/127.0.0.1/notaport/", "400")]
    public async Task Connect_PathTheTemplatesDoNotServe_IsRefusedAsTheHttp3PathRefusesIt(string path, string status)
    {
        var run = Start([Bytes(UpgradeRequest(path))]);

        await run.Serving;

        Assert.StartsWith($"HTTP/1.1 {status} ", Text(run.Connection));
        Assert.IsEmpty(run.Server.Origin.Requests);
    }

    [TestMethod]
    public async Task Connect_UdpUpgradeOnTheIpTemplate_Is400()
    {
        var run = Start([Bytes(UpgradeRequest(IpPath))]);

        await run.Serving;

        Assert.StartsWith("HTTP/1.1 400 ", Text(run.Connection));
        Assert.AreEqual(MasqueTunnelEvent.Refused, run.Server.Tunnels.Single().State);
        Assert.AreEqual(MasqueTunnelEvent.ConnectUdp, run.Server.Tunnels.Single().TunnelKind);
    }

    [TestMethod]
    [DataRow("GET", "Upgrade", "websocket")]
    [DataRow("POST", "Upgrade", "connect-udp")]
    [DataRow("GET", "keep-alive", "connect-udp")]
    public async Task Request_ThatIsNotAnUpgradeToAMasqueProtocol_Is405AllowingGet(string method, string connection, string protocol)
    {
        var run = Start([Bytes(UpgradeRequest(UdpPath, protocol, method, connection: connection))]);

        await run.Serving;

        var answer = Text(run.Connection);
        Assert.StartsWith("HTTP/1.1 405 Method Not Allowed\r\n", answer);
        StringAssert.Contains(answer, "allow: GET\r\n");
        Assert.IsEmpty(run.Server.Tunnels, "A refusal with no tunnel kind publishes no event.");
    }

    [TestMethod]
    public async Task Request_WithoutHost_Is400()
    {
        var run = Start([Bytes("GET " + UdpPath + " HTTP/1.1\r\nConnection: Upgrade\r\nUpgrade: connect-udp\r\n\r\n")]);

        await run.Serving;

        Assert.StartsWith("HTTP/1.1 400 ", Text(run.Connection));
    }

    [TestMethod]
    public async Task Request_WithAMalformedHead_Is400AndNotATunnel()
    {
        var run = Start([Bytes("GARBAGE\r\n\r\n")]);

        await run.Serving;

        Assert.StartsWith("HTTP/1.1 400 Bad Request\r\n", Text(run.Connection));
    }

    [TestMethod]
    [DataRow("")]
    [DataRow("GET /.well-known/masque/udp/1.1.1.1/1/ HTTP/1.1\r\nHost: x\r\n")]
    public async Task Connection_ClosedBeforeAWholeHead_IsAnsweredNothing(string sent)
    {
        var run = Start(sent.Length == 0 ? [] : [Bytes(sent)]);

        await run.Serving;

        Assert.IsEmpty(run.Connection.WrittenBytes);
    }

    [TestMethod]
    public async Task Login_WithoutCredentials_Is407WithTheChallengesAndNoTunnel()
    {
        var run = Start([Bytes(UpgradeRequest(UdpPath))], policy: new UnitTestScriptedAuthentication());

        await run.Serving;

        var answer = Text(run.Connection);
        Assert.StartsWith("HTTP/1.1 407 Proxy Authentication Required\r\n", answer);
        StringAssert.Contains(answer, "proxy-authenticate: Basic realm=\"surl\"\r\n");
        Assert.IsEmpty(run.Server.Origin.Requests);
    }

    [TestMethod]
    public async Task Login_WrongPasswordUnderSurlsOwnPolicy_Is407WithTheChallengeAsAMissingLoginIs()
    {
        var policy = UnitTestRealAuthentication.ForAlice(new RecordingSurlEventPublisher());
        var run = Start([Bytes(UpgradeRequest(UdpPath, extra: $"Proxy-Authorization: {UnitTestRealAuthentication.WrongPassword}\r\n"))], policy: policy);

        await run.Serving;

        var answer = Text(run.Connection);
        Assert.StartsWith("HTTP/1.1 407 Proxy Authentication Required\r\n", answer);
        StringAssert.Contains(answer, "proxy-authenticate: Basic realm=\"surl\", charset=\"UTF-8\"\r\n");
        Assert.IsEmpty(run.Server.Origin.Requests);
    }

    // The TCP port agrees no ALPN protocol, so there is no HTTP/2 form; a client that sends the preface anyway is not HTTP/1.x.
    [TestMethod]
    public async Task Connection_SendingTheHttp2Preface_IsAnswered400WithNoLoginJudged()
    {
        var policy = new UnitTestScriptedAuthentication();
        var run = Start([Bytes("PRI * HTTP/2.0\r\n\r\nSM\r\n\r\n")], policy: policy);

        await run.Serving;

        Assert.StartsWith("HTTP/1.1 400 Bad Request\r\n", Text(run.Connection));
        Assert.IsEmpty(policy.Requests);
        Assert.IsEmpty(run.Server.Origin.Requests);
    }

    [TestMethod]
    public async Task Login_GoodProxyCredentials_OpenTheTunnel()
    {
        var policy = new UnitTestScriptedAuthentication();
        var run = Start([Bytes(UpgradeRequest(UdpPath, extra: $"Proxy-Authorization: {UnitTestScriptedAuthentication.GoodAuthorization}\r\n"))], policy: policy);

        await run.Serving;

        StringAssert.Contains(Text(run.Connection), "101 Switching Protocols");
        Assert.AreEqual("127.0.0.1:18050", policy.Requests.Single().Target);
    }

    [TestMethod]
    public async Task Fault_ErrorRuleWithStatusAndText_AnswersItAndOpensNoFlow()
    {
        var rule = new FaultRule("f1", FaultKind.Error) { Scheme = "masque", Stage = FaultStage.Command, Command = "CONNECT", Reply = "503 try later" };
        var run = Start([Bytes(UpgradeRequest(UdpPath))], faults: new ScriptedFaultPlan(rule));

        await run.Serving;

        var answer = Text(run.Connection);
        Assert.StartsWith("HTTP/1.1 503 Error\r\n", answer);
        StringAssert.Contains(answer, "content-length: 9\r\n");
        Assert.EndsWith("try later", answer);
        Assert.IsEmpty(run.Server.Origin.Requests);
        Assert.AreEqual(MasqueTunnelEvent.Refused, run.Server.Tunnels.Single().State);
    }

    [TestMethod]
    public async Task Fault_DropRule_ResetsTheConnectionWithNoAnswer()
    {
        var rule = new FaultRule("f2", FaultKind.Drop) { Scheme = "masque", Stage = FaultStage.Command, Command = "CONNECT" };
        var run = Start([Bytes(UpgradeRequest(UdpPath))], faults: new ScriptedFaultPlan(rule));

        await run.Serving;

        Assert.IsTrue(run.Connection.Aborted);
        Assert.IsEmpty(run.Connection.WrittenBytes);
        Assert.AreEqual(MasqueTunnelEvent.Refused, run.Server.Tunnels.Single().State);
    }

    [TestMethod]
    public async Task Fault_DropRuleOnReceive_DiscardsTheDatagramCapsule()
    {
        var rule = new FaultRule("f3", FaultKind.Drop) { Scheme = "masque", Stage = FaultStage.Command, Command = MasqueFaultingTunnelStream.ReceiveCommand };
        var run = Start([Bytes(UpgradeRequest(UdpPath)), Capsule(0x00, "00AA")], faults: new ScriptedFaultPlan(rule));

        await run.Serving;

        Assert.IsEmpty(run.Server.Origin.Flows.Single().SentDatagrams);
    }

    [TestMethod]
    public async Task ConnectIp_UpgradeRequest_IsAnswered101AssignsAnAddressAndPublishesItsEvents()
    {
        var run = Start([Bytes(UpgradeRequest(IpPath, "connect-ip"))]);

        await run.Serving;

        var answer = Text(run.Connection);
        Assert.StartsWith("HTTP/1.1 101 Switching Protocols\r\n", answer);
        StringAssert.Contains(answer, "upgrade: connect-ip\r\n");
        Assert.IsGreaterThan(answer.IndexOf("\r\n\r\n", StringComparison.Ordinal) + 4, answer.Length, "ADDRESS_ASSIGN and ROUTE_ADVERTISEMENT capsules follow the head.");
        CollectionAssert.AreEqual(
            new[] { MasqueTunnelEvent.Opened, MasqueTunnelEvent.Closed },
            run.Server.Tunnels.Select(tunnel => tunnel.State).ToArray());
        Assert.IsTrue(run.Server.Tunnels.All(tunnel => tunnel.TunnelKind == MasqueTunnelEvent.ConnectIp));
        Assert.IsFalse(run.Connection.Aborted);
    }

    [TestMethod]
    public async Task ConnectIp_EmptyAddressRequestCapsule_AbortsTheConnection()
    {
        var run = Start([Bytes(UpgradeRequest(IpPath, "connect-ip")), Capsule(0x02, string.Empty)]);

        await run.Serving;

        Assert.IsTrue(run.Connection.Aborted);
        Assert.AreEqual(MasqueTunnelEvent.Closed, run.Server.Tunnels.Last().State);
    }

    [TestMethod]
    [DataRow("/.well-known/masque/ip/8.8.8.8/*/", "403")]
    [DataRow("/.well-known/masque/ip/target.example/*/", "502")]
    public async Task ConnectIp_TargetOutsideTheScope_IsRefusedWithItsStatus(string path, string status)
    {
        var run = Start([Bytes(UpgradeRequest(path, "connect-ip"))]);

        await run.Serving;

        Assert.StartsWith($"HTTP/1.1 {status} ", Text(run.Connection));
        Assert.AreEqual(MasqueTunnelEvent.Refused, run.Server.Tunnels.Single().State);
        Assert.AreEqual(MasqueTunnelEvent.ConnectIp, run.Server.Tunnels.Single().TunnelKind);
    }

    [TestMethod]
    public void Constructor_NullArgument_Throws()
    {
        Assert.ThrowsExactly<ArgumentNullException>(() => new MasqueUpgradeProtocolServer(null!, new InMemoryUdpOriginConnector()));
        Assert.ThrowsExactly<ArgumentNullException>(() => new MasqueUpgradeProtocolServer(new AnonymousAuthenticationPolicy(), null!));
    }

    [TestMethod]
    public async Task ServeAsync_NullArgument_Throws()
    {
        var server = new MasqueUpgradeProtocolServer(new AnonymousAuthenticationPolicy(), new InMemoryUdpOriginConnector());
        var run = Start([]);
        await run.Serving;

        Assert.ThrowsExactly<ArgumentNullException>(() => server.ServeAsync(null!, null!));
        Assert.ThrowsExactly<ArgumentNullException>(() => server.ServeAsync(run.Connection, null!));
    }

    [TestMethod]
    public void Server_ClaimsTheMasqueSchemeAndRedactsCredentialsFromTheLog()
    {
        var server = new MasqueUpgradeProtocolServer(new AnonymousAuthenticationPolicy(), new InMemoryUdpOriginConnector());

        CollectionAssert.AreEqual(new[] { "masque" }, server.Schemes.ToArray());
        var redactor = server.CreateRedactor(new ExchangeRedactionContext(1, "masque"));
        var output = new System.Buffers.ArrayBufferWriter<byte>();
        redactor.Redact(Bytes("GET / HTTP/1.1\r\nProxy-Authorization: Basic c2VjcmV0\r\n\r\n"), output);
        redactor.Flush(output);
        var text = Encoding.Latin1.GetString(output.WrittenSpan);
        Assert.DoesNotContain("c2VjcmV0", text);
    }

    private Run StartDelayed(string command, UnitTestTimerRecordingClock clock, bool peerHalfCloses, params byte[][] afterRequest)
    {
        var rule = new FaultRule("f4", FaultKind.Delay) { Scheme = "masque", Stage = FaultStage.Command, Command = command, DelayMilliseconds = 60_000 };
        return Start([Bytes(UpgradeRequest(UdpPath)), .. afterRequest], peerHalfCloses, faults: new ScriptedFaultPlan(rule), clock: clock);
    }

    private Task UntilServedAsync(Run run) => run.Serving.WaitAsync(TimeSpan.FromSeconds(15), Token);

    [TestMethod]
    public async Task Connect_Delayed_EndsWhenTheClientClosesTheConnection()
    {
        var run = StartDelayed("CONNECT", new UnitTestTimerRecordingClock(), peerHalfCloses: true);

        await UntilServedAsync(run);

        Assert.IsEmpty(run.Connection.WrittenBytes);
        Assert.IsEmpty(run.Server.Origin.Requests);
        Assert.IsEmpty(run.Server.Tunnels);
    }

    [TestMethod]
    public async Task Connect_Delayed_EndsWhenTheClientResetsTheConnectionDuringTheHold()
    {
        var clock = new UnitTestTimerRecordingClock();
        var run = StartDelayed("CONNECT", clock, peerHalfCloses: false);
        await UntilAsync(() => clock.HasTimerSetFor(TimeSpan.FromSeconds(60)));
        Assert.IsFalse(run.Serving.IsCompleted, "The answer is held.");

        run.Connection.Abort();
        await UntilServedAsync(run);

        Assert.IsEmpty(run.Connection.WrittenBytes);
        Assert.IsEmpty(run.Server.Tunnels);
    }

    [TestMethod]
    public async Task Connect_Delayed_IsAnsweredOnceTheDelayElapsesWhileTheClientStays()
    {
        var clock = new UnitTestTimerRecordingClock();
        var run = StartDelayed("CONNECT", clock, peerHalfCloses: false);
        await UntilAsync(() => clock.HasTimerSetFor(TimeSpan.FromSeconds(60)));

        clock.Advance(TimeSpan.FromSeconds(60));
        await UntilAsync(() => run.Server.Tunnels.Count == 1);
        await run.Cancel.CancelAsync();
        await UntilServedAsync(run);

        Assert.StartsWith("HTTP/1.1 101 ", Text(run.Connection));
    }

    [TestMethod]
    public async Task Datagram_Delayed_EndsWhenTheClientClosesTheConnection()
    {
        var run = StartDelayed(MasqueFaultingTunnelStream.ReceiveCommand, new UnitTestTimerRecordingClock(), peerHalfCloses: true, Capsule(0x00, "00AA"));

        await UntilServedAsync(run);

        Assert.IsEmpty(run.Server.Origin.Flows.Single().SentDatagrams);
        Assert.AreEqual(MasqueTunnelEvent.Closed, run.Server.Tunnels.Last().State);
    }

    [TestMethod]
    public async Task Datagram_Delayed_EndsWhenTheClientResetsTheConnectionDuringTheHold()
    {
        var clock = new UnitTestTimerRecordingClock();
        var run = StartDelayed(MasqueFaultingTunnelStream.ReceiveCommand, clock, peerHalfCloses: false, Capsule(0x00, "00AA"));
        await UntilAsync(() => clock.HasTimerSetFor(TimeSpan.FromSeconds(60)));
        Assert.IsFalse(run.Serving.IsCompleted, "The datagram is held.");

        run.Connection.Abort();
        await UntilServedAsync(run);

        Assert.IsEmpty(run.Server.Origin.Flows.Single().SentDatagrams);
        Assert.IsTrue(run.Server.Origin.Flows.Single().Disposed);
    }

    [TestMethod]
    public async Task Datagram_Delayed_IsRelayedOnceTheDelayElapsesWhileTheClientStays()
    {
        var clock = new UnitTestTimerRecordingClock();
        var run = StartDelayed(MasqueFaultingTunnelStream.ReceiveCommand, clock, peerHalfCloses: false, Capsule(0x00, "00AA"));
        await UntilAsync(() => clock.HasTimerSetFor(TimeSpan.FromSeconds(60)));

        clock.Advance(TimeSpan.FromSeconds(60));
        await UntilAsync(() => run.Server.Origin.Flows.Single().SentDatagrams.Count == 1);
        await run.Cancel.CancelAsync();
        await UntilServedAsync(run);

        CollectionAssert.AreEqual(Convert.FromHexString("AA"), run.Server.Origin.Flows.Single().SentDatagrams[0]);
    }

    [TestMethod]
    public async Task Datagram_DelayedWithMoreUnreadThanTheWatchHolds_IsStillRelayedAfterTheDelay()
    {
        var clock = new UnitTestTimerRecordingClock();
        // A capsule of an unknown type (0x21), 70000 bytes long, which is past the watch's 64 KiB read-ahead.
        byte[] longCapsule = [0x21, 0x80, 0x01, 0x11, 0x70, .. new byte[70_000]];
        var run = StartDelayed(MasqueFaultingTunnelStream.ReceiveCommand, clock, peerHalfCloses: true, Capsule(0x00, "00AA"), longCapsule);
        await UntilAsync(() => clock.HasTimerSetFor(TimeSpan.FromSeconds(60)));
        Assert.IsFalse(run.Serving.IsCompleted, "The datagram is held.");

        clock.Advance(TimeSpan.FromSeconds(60));
        await UntilServedAsync(run);

        CollectionAssert.AreEqual(Convert.FromHexString("AA"), run.Server.Origin.Flows.Single().SentDatagrams.Single());
    }

    [TestMethod]
    public async Task Reply_Delayed_IsSentOnceTheDelayElapses()
    {
        var clock = new UnitTestTimerRecordingClock();
        var run = StartDelayed(MasqueFaultingTunnelStream.SendCommand, clock, peerHalfCloses: false);
        await UntilAsync(() => run.Server.Tunnels.Count == 1);
        run.Server.Origin.Flows.Single().DeliverFromOrigin(Convert.FromHexString("010203"));
        await UntilAsync(() => clock.HasTimerSetFor(TimeSpan.FromSeconds(60)));

        clock.Advance(TimeSpan.FromSeconds(60));
        await UntilAsync(() => run.Connection.WrittenBytes.AsSpan().IndexOf(Capsule(0x00, "00010203")) >= 0);
        await run.Cancel.CancelAsync();
        await UntilServedAsync(run);
    }

    private Run StartIpEchoWithDelayedReply(UnitTestTimerRecordingClock clock, bool peerHalfCloses)
    {
        var rule = new FaultRule("f4", FaultKind.Delay) { Scheme = "masque", Stage = FaultStage.Command, Command = MasqueFaultingTunnelStream.SendCommand, DelayMilliseconds = 60_000 };
        var echo = Convert.ToHexString(UnitTestIpPackets.InDatagram(UnitTestIpPackets.Ipv4(1, UnitTestIpPackets.Client, UnitTestIpPackets.Proxy, UnitTestIpPackets.EchoRequest([1, 2, 3]))));
        return Start([Bytes(UpgradeRequest(IpPath, "connect-ip")), Capsule(0x00, echo)], peerHalfCloses, faults: new ScriptedFaultPlan(rule), clock: clock);
    }

    [TestMethod]
    public async Task EchoReply_Delayed_EndsWhenTheClientClosesTheConnection()
    {
        var run = StartIpEchoWithDelayedReply(new UnitTestTimerRecordingClock(), peerHalfCloses: true);

        await UntilServedAsync(run);

        Assert.AreEqual(MasqueTunnelEvent.Closed, run.Server.Tunnels.Last().State);
    }

    [TestMethod]
    public async Task EchoReply_Delayed_EndsWhenTheClientResetsTheConnectionDuringTheHold()
    {
        var clock = new UnitTestTimerRecordingClock();
        var run = StartIpEchoWithDelayedReply(clock, peerHalfCloses: false);
        await UntilAsync(() => clock.HasTimerSetFor(TimeSpan.FromSeconds(60)));
        Assert.IsFalse(run.Serving.IsCompleted, "The reply is held.");

        run.Connection.Abort();
        await UntilServedAsync(run);

        Assert.AreEqual(MasqueTunnelEvent.Closed, run.Server.Tunnels.Last().State);
    }
    private async Task UntilAsync(Func<bool> condition)
    {
        var deadline = DateTime.UtcNow.AddSeconds(15);
        while (!condition())
        {
            Assert.IsLessThan(deadline, DateTime.UtcNow, "The condition did not hold in time.");
            await Task.Delay(10, Token);
        }
    }
}
