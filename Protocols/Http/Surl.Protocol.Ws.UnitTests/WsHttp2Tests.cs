using Surl.Content;
using Surl.Hpack;
using Surl.Http2;
using Surl.Protocol.Abstractions;
using Surl.WebSocket;
using static Surl.Protocol.Ws.ClientFrames;
using static Surl.Protocol.Ws.WsServerHarness;

namespace Surl.Protocol.Ws;

/// <summary>
/// A WebSocket opened by HTTP/2 extended <c>CONNECT</c> (RFC 8441 sections 3 to 5; ADR-0227 decisions 1, 2 and 4). The
/// client's frames are written by hand with the HTTP/2 test client from the RFC's own header fields, and its WebSocket
/// frames are RFC 6455 section 5.7's masked examples. Upstream curl 8.21.0 cannot send an extended <c>CONNECT</c>
/// (ADR-0227, "Measured"), so every expected byte comes from the specification.
/// </summary>
[TestClass]
public sealed class WsHttp2Tests
{
    private static readonly byte[] EchoedHello = [0x81, 0x05, .. "Hello"u8];

    private static readonly byte[] CloseEchoed1000 = [0x88, 0x02, 0x03, 0xE8];

    private static readonly HttpAuthenticationVerdict Challenge = new(HttpAuthenticationOutcome.Challenge, ["Basic realm=\"surl\""], null);

    private static readonly HttpAuthenticationVerdict Forbidden = new(HttpAuthenticationOutcome.Forbidden, [], null);

    public TestContext TestContext { get; set; } = null!;

    [TestMethod]
    public async Task ExtendedConnect_WithEcho_Answers200AndEchoesAMaskedTextFrameUnmasked()
    {
        var run = await ServeAsync(Server(), Session(1, Connect(), Masked(0x81, "Hello"), Close(1000)));

        var response = Http2TestClient.Responses(run.Connection.WrittenBytes)[1];
        Assert.AreEqual("200", response.Status);
        CollectionAssert.AreEqual(new[] { ":status", "date", "server" }, response.Fields.Select(field => field.Name).ToArray());
        Assert.AreEqual("Mon, 28 Sep 2026 12:00:00 GMT", response.Fields.Single(field => field.Name == "date").Value);
        AssertBytes([.. EchoedHello, .. CloseEchoed1000], response.Body.ToArray());
        Assert.IsTrue(response.EndedOnData);
        Assert.IsNull(response.ResetCode);
    }

    [TestMethod]
    public async Task ExtendedConnect_SendsEnableConnectProtocolInTheServersSettings()
    {
        var run = await ServeAsync(Server(), Session(1, Connect(), Close(1000)));

        var settings = (Http2SettingsFrame)Http2TestClient.Frames(run.Connection.WrittenBytes)[0];
        Assert.IsTrue(settings.Settings.Contains(new Http2Setting(Http2SettingIdentifier.EnableConnectProtocol, 1)));
    }

    [TestMethod]
    public async Task TwoWebSocketsOnTwoStreams_AreServedIndependently()
    {
        var client = new Http2TestClient();
        var run = await ServeAsync(
            Server(),
            Http2TestClient.Concat(
                Http2TestClient.Start(),
                client.Headers(1, Connect(), endStream: false),
                client.Headers(3, Connect(), endStream: false),
                Data(3, Masked(0x81, "three")),
                Data(1, Masked(0x81, "one")),
                Data(1, Close(1000), endStream: true),
                Data(3, Close(1000), endStream: true)));

        var responses = Http2TestClient.Responses(run.Connection.WrittenBytes);
        AssertBytes([0x81, 0x03, .. "one"u8, .. CloseEchoed1000], responses[1].Body.ToArray());
        AssertBytes([0x81, 0x05, .. "three"u8, .. CloseEchoed1000], responses[3].Body.ToArray());
        Assert.IsTrue(responses[1].EndedOnData);
        Assert.IsTrue(responses[3].EndedOnData);
    }

    [TestMethod]
    public async Task SubprotocolOffered_IsChosenNamedIn200AndAnswersTheMessages()
    {
        var run = await ServeAsync(
            Server(subprotocols: new WebSocketSubprotocolSet([new GreetingSubprotocol("b")])),
            Session(1, Connect(("sec-websocket-protocol", "a, b")), Masked(0x81, "hi"), Close(1000)));

        var response = Http2TestClient.Responses(run.Connection.WrittenBytes)[1];
        Assert.AreEqual("200", response.Status);
        Assert.AreEqual("b", response.Fields.Single(field => field.Name == "sec-websocket-protocol").Value);
        AssertBytes([0x81, 0x08, .. "greeting"u8, .. CloseEchoed1000], response.Body.ToArray());
        var negotiated = run.Events.Events.OfType<WebSocketSubprotocolEvent>().Single();
        Assert.AreEqual("b", negotiated.Subprotocol);
    }

    [TestMethod]
    public async Task OpenedEvent_NamesHttpVersion2ThePathAndTheSubprotocol()
    {
        var run = await ServeAsync(
            Server(subprotocols: new WebSocketSubprotocolSet([new GreetingSubprotocol("b")])),
            Session(1, ConnectAt("/chat?x=1", ("sec-websocket-protocol", "b")), Close(1000)));

        var opened = run.Events.Events.OfType<WebSocketOpenedEvent>().Single();
        Assert.AreEqual(new WebSocketOpenedEvent(1, "ws", null, "2", "/chat", "b"), opened);
    }

    [TestMethod]
    public async Task EchoSession_IsFirstHeadServedThenNothingOtherWriteHappensBeforeThe200()
    {
        var run = await ServeAsync(Server(), Session(1, Connect(), Close(1000)));

        Assert.Contains("WebSocket extended CONNECT accepted for /, echoing", run.Log.Notes);
    }

    [TestMethod]
    public async Task ServedPath_IsSentAsOneBinaryMessageThenAnEmptyClose()
    {
        var run = await ServeAsync(Server(echo: false), Session(1, ConnectAt("/chat"), Close(1000)));

        var response = Http2TestClient.Responses(run.Connection.WrittenBytes)[1];
        Assert.AreEqual("200", response.Status);
        Assert.StartsWith("\u0082\u0004chat", Latin1(response.Body.ToArray()));
        Assert.Contains("WebSocket extended CONNECT accepted for /chat", run.Log.Notes);
    }

    [TestMethod]
    public async Task SecWebSocketKey_IsIgnored_And200CarriesNoAcceptConnectOrUpgrade()
    {
        var run = await ServeAsync(Server(), Session(1, Connect(("sec-websocket-key", "dGhlIHNhbXBsZSBub25jZQ==")), Close(1000)));

        var response = Http2TestClient.Responses(run.Connection.WrittenBytes)[1];
        Assert.AreEqual("200", response.Status);
        CollectionAssert.DoesNotContain(response.Fields.Select(field => field.Name).ToArray(), "sec-websocket-accept");
        CollectionAssert.DoesNotContain(response.Fields.Select(field => field.Name).ToArray(), "connection");
        CollectionAssert.DoesNotContain(response.Fields.Select(field => field.Name).ToArray(), "upgrade");
    }

    [TestMethod]
    [DataRow(new string[0], DisplayName = "missing")]
    [DataRow(new[] { "12" }, DisplayName = "wrong")]
    [DataRow(new[] { "13", "13" }, DisplayName = "twice")]
    public async Task SecWebSocketVersion_NotExactlyOne13_Is426WithVersion13(string[] versions)
    {
        var fields = Connect().Where(field => field.Name != "sec-websocket-version").Concat(versions.Select(value => new HpackHeaderField("sec-websocket-version", value)));

        var run = await ServeAsync(Server(), Session(1, fields, []));

        AssertRefusal(run, "426", ("sec-websocket-version", "13"));
    }

    [TestMethod]
    public async Task SchemeNotMatchingTheListener_IsAStreamErrorProtocolError()
    {
        var fields = Connect().Select(field => field.Name == ":scheme" ? new HpackHeaderField(":scheme", "https") : field);

        var run = await ServeAsync(Server(), Session(1, fields, []));

        Assert.AreEqual(Http2ErrorCode.ProtocolError, Http2TestClient.Responses(run.Connection.WrittenBytes)[1].ResetCode);
    }

    [TestMethod]
    public async Task ConnectionField_IsAStreamErrorProtocolError()
    {
        var run = await ServeAsync(Server(), Session(1, Connect(("connection", "Upgrade")), []));

        Assert.AreEqual(Http2ErrorCode.ProtocolError, Http2TestClient.Responses(run.Connection.WrittenBytes)[1].ResetCode);
    }

    [TestMethod]
    public async Task UnknownProtocol_Is501()
    {
        var fields = Connect().Select(field => field.Name == ":protocol" ? new HpackHeaderField(":protocol", "other") : field);

        var run = await ServeAsync(Server(), Session(1, fields, []));

        Assert.AreEqual("501", Http2TestClient.Responses(run.Connection.WrittenBytes)[1].Status);
    }

    [TestMethod]
    public async Task LoginChallenged_Is401WithTheChallenge()
    {
        var run = await ServeAsync(Server(policy: new UnitTestAuthenticationPolicy(_ => Challenge)), Session(1, Connect(), []));

        AssertRefusal(run, "401", ("www-authenticate", "Basic realm=\"surl\""));
    }

    [TestMethod]
    public async Task LoginForbidden_Is403()
    {
        var run = await ServeAsync(Server(policy: new UnitTestAuthenticationPolicy(_ => Forbidden)), Session(1, Connect(), []));

        AssertRefusal(run, "403");
    }

    [TestMethod]
    public async Task LoginProceeding_JudgesTheOpeningAsAGetOfThePathWithItsFields()
    {
        var policy = new UnitTestAuthenticationPolicy(_ => new HttpAuthenticationVerdict(HttpAuthenticationOutcome.Proceed, [], "alice"));

        var run = await ServeAsync(Server(policy: policy), Session(1, ConnectAt("/chat", ("authorization", "Basic YTpi")), Close(1000)));

        var judged = policy.JudgedRequests.Single();
        Assert.AreEqual("GET", judged.Method);
        Assert.AreEqual("/chat", judged.Target);
        Assert.IsFalse(judged.IsWrite);
        Assert.IsTrue(judged.Fields.Any(field => field is { Key: "authorization", Value: "Basic YTpi" }));
        Assert.AreEqual("alice", run.Events.Events.OfType<WebSocketOpenedEvent>().Single().Account);
    }

    [TestMethod]
    public async Task PathNotServed_Is404()
    {
        var run = await ServeAsync(Server(echo: false), Session(1, ConnectAt("/nothing"), []));

        AssertRefusal(run, "404");
    }

    [TestMethod]
    public async Task OfferNotATokenList_Is400()
    {
        var run = await ServeAsync(
            Server(subprotocols: new WebSocketSubprotocolSet([new GreetingSubprotocol("b")])),
            Session(1, Connect(("sec-websocket-protocol", "a b")), []));

        AssertRefusal(run, "400");
    }

    [TestMethod]
    public async Task OfferNamingNoneServed_WhenRequired_Is400()
    {
        var run = await ServeAsync(
            Server(subprotocols: new WebSocketSubprotocolSet([new GreetingSubprotocol("b")]), required: true),
            Session(1, Connect(("sec-websocket-protocol", "a")), []));

        AssertRefusal(run, "400");
    }

    [TestMethod]
    public async Task GetWithoutProtocol_Is426WithVersion13()
    {
        var client = new Http2TestClient();
        var run = await ServeAsync(Server(), Http2TestClient.Concat(Http2TestClient.Start(), client.Get(1, "/")));

        AssertRefusal(run, "426", ("sec-websocket-version", "13"));
    }

    [TestMethod]
    [DataRow("POST", DisplayName = "POST")]
    [DataRow("CONNECT", DisplayName = "plain CONNECT")]
    public async Task OtherMethodWithoutProtocol_Is405WithAllowGet(string method)
    {
        var client = new Http2TestClient();
        var fields = method == "CONNECT" ? [new HpackHeaderField(":method", "CONNECT"), new(":authority", "127.0.0.1:18301")] : Http2TestClient.RequestFields(method, "/");

        var run = await ServeAsync(Server(), Http2TestClient.Concat(Http2TestClient.Start(), client.Headers(1, fields, endStream: true)));

        AssertRefusal(run, "405", ("allow", "GET"));
    }

    [TestMethod]
    public async Task PlainRequest_LoginChallenged_Is401()
    {
        var client = new Http2TestClient();
        var run = await ServeAsync(Server(policy: new UnitTestAuthenticationPolicy(_ => Challenge)), Http2TestClient.Concat(Http2TestClient.Start(), client.Get(1, "/")));

        AssertRefusal(run, "401", ("www-authenticate", "Basic realm=\"surl\""));
    }

    [TestMethod]
    public async Task Http1Upgrade_OnTheSameListener_Still101AfterThePrefaceCheck()
    {
        var connection = new InMemoryConnection([RecordedFixture.ReadRequestBytes("upgrade-101")]);
        var events = new RecordingSurlEventPublisher();
        var context = Context(new RecordingExchangeLog(), new ManualTimeProvider(Now), TestContext.CancellationToken) with { Events = events };

        await WithinTimeout(Server(echo: false).ServeAsync(connection, context));

        Assert.AreEqual(Recorded101Response, Latin1(connection.WrittenBytes));
        Assert.AreEqual("1.1", events.Events.OfType<WebSocketOpenedEvent>().Single().HttpVersion);
    }

    [TestMethod]
    public async Task Http1Upgrade_WhenHttp2IsNotServed_PublishesTheOpenedEventToo()
    {
        var connection = new InMemoryConnection([RecordedFixture.ReadRequestBytes("upgrade-101")]);
        var events = new RecordingSurlEventPublisher();
        var context = Context(new RecordingExchangeLog(), new ManualTimeProvider(Now), TestContext.CancellationToken) with { Events = events };

        await WithinTimeout(Server(echo: false, servesHttp2: false).ServeAsync(connection, context));

        Assert.AreEqual(new WebSocketOpenedEvent(1, "ws", null, "1.1", "/chat", string.Empty), events.Events.OfType<WebSocketOpenedEvent>().Single());
    }

    [TestMethod]
    public async Task PrefaceStart_ThenNoMoreBeforeTheHeadTimeout_ClosesWithNoBytesAndSaysSo()
    {
        var clock = new ManualTimeProvider(Now);
        var connection = new InMemoryConnection([Http2TestClient.Preface[..8]], peerHalfClosesWhenExhausted: false);
        var log = new RecordingExchangeLog();
        var serving = Server().ServeAsync(connection, Context(log, clock, TestContext.CancellationToken));

        await WaitUntilAsync(() => clock.ActiveTimerCount == 1);
        clock.Advance(ExchangeLimits.Default.HeadTimeout);
        await WithinTimeout(serving);

        Assert.IsEmpty(connection.WrittenBytes);
        Assert.Contains("The 8 bytes read are the start of the HTTP/2 connection preface, which was not complete within the head timeout; closed with no bytes.", log.Notes);
    }

    [TestMethod]
    public async Task NoByteBeforeTheHeadTimeout_ClosesWithNoBytesAndSaysSo()
    {
        var clock = new ManualTimeProvider(Now);
        var connection = new InMemoryConnection([], peerHalfClosesWhenExhausted: false);
        var log = new RecordingExchangeLog();
        var serving = Server().ServeAsync(connection, Context(log, clock, TestContext.CancellationToken));

        await WaitUntilAsync(() => clock.ActiveTimerCount == 1);
        clock.Advance(ExchangeLimits.Default.HeadTimeout);
        await WithinTimeout(serving);

        Assert.IsEmpty(connection.WrittenBytes);
        Assert.Contains("No request head was read: HeadTimedOutBeforeAnyByte; closed with no bytes.", log.Notes);
    }

    [TestMethod]
    public async Task HeadTimeoutInfinite_WaitsWithNoTimerLimit()
    {
        var connection = new InMemoryConnection([Http2TestClient.Concat(Http2TestClient.Start(), new Http2TestClient().Headers(1, Connect(), endStream: false), Data(1, Close(1000), endStream: true))]);
        var context = Context(new RecordingExchangeLog(), new ManualTimeProvider(Now), TestContext.CancellationToken, ExchangeLimits.Default with { HeadTimeout = Timeout.InfiniteTimeSpan });

        await WithinTimeout(Server().ServeAsync(connection, context));

        Assert.IsTrue(Http2TestClient.Responses(connection.WrittenBytes)[1].EndedOnData);
    }

    [TestMethod]
    public async Task TlsWithAlpnH2_IsServedAsHttp2()
    {
        var tls = InMemoryConnection.DefaultUpgradeTlsSession with { ApplicationProtocol = "h2" };
        var connection = new InMemoryConnection([Session(1, Connect(), Close(1000))], initialTlsSession: tls);

        await WithinTimeout(Server().ServeAsync(connection, Context(new RecordingExchangeLog(), new ManualTimeProvider(Now), TestContext.CancellationToken)));

        Assert.AreEqual("200", Http2TestClient.Responses(connection.WrittenBytes)[1].Status);
    }

    [TestMethod]
    public async Task TlsWithAnotherAlpn_IsNeverLookedAtForAPreface()
    {
        var tls = InMemoryConnection.DefaultUpgradeTlsSession with { ApplicationProtocol = "http/1.1" };
        var connection = new InMemoryConnection([RecordedFixture.ReadRequestBytes("upgrade-101")], initialTlsSession: tls);

        await WithinTimeout(Server(echo: false).ServeAsync(connection, Context(new RecordingExchangeLog(), new ManualTimeProvider(Now), TestContext.CancellationToken)));

        Assert.AreEqual(Recorded101Response, Latin1(connection.WrittenBytes));
    }

    [TestMethod]
    public async Task ChosenCloseRule_Is200ThenTheCloseAndEndStream()
    {
        var rule = new FaultRule("f1", FaultKind.Error) { Reply = "1013 try later" };

        var run = await ServeAsync(Server(), Session(1, Connect(("sec-websocket-protocol", "a")), []), new ScriptedFaultPlan(rule));

        var response = Http2TestClient.Responses(run.Connection.WrittenBytes)[1];
        Assert.AreEqual("200", response.Status);
        AssertBytes([0x88, 0x0B, 0x03, 0xF5, .. "try later"u8], response.Body.ToArray());
        Assert.IsTrue(response.EndedOnData);
        Assert.AreEqual(new FaultAppliedEvent("f1", FaultKind.Error, FaultStage.Command, 1, "/"), run.Events.Events.OfType<FaultAppliedEvent>().Single());
        Assert.IsEmpty(run.Events.Events.OfType<WebSocketOpenedEvent>().ToList());
    }

    [TestMethod]
    public async Task DropRule_ResetsTheStreamCancel()
    {
        var rule = new FaultRule("f1", FaultKind.Drop);

        var run = await ServeAsync(Server(), Session(1, Connect(), []), new ScriptedFaultPlan(rule));

        var response = Http2TestClient.Responses(run.Connection.WrittenBytes)[1];
        Assert.AreEqual(Http2ErrorCode.Cancel, response.ResetCode);
        Assert.IsEmpty(response.HeaderBlocks);
    }

    // The hold is on a clock nobody advances, so only the reset can end it.
    [TestMethod]
    public async Task ClientResetsAStreamHeldByAFaultDelay_EndsTheHoldWithNothingWrittenOnTheStream()
    {
        var rule = new FaultRule("f1", FaultKind.Delay) { Stage = FaultStage.Command, DelayMilliseconds = 500 };
        var idleClock = new RecordingIdleClock();
        var client = new Http2TestClient();
        var connection = new ControlledClientConnection(int.MaxValue);
        var context = Context(new RecordingExchangeLog(), new ManualTimeProvider(Now), TestContext.CancellationToken) with
        {
            Faults = new ScriptedFaultPlan(rule),
            IdleClock = idleClock,
        };
        var serving = Server().ServeAsync(connection, context);
        connection.Send(Http2TestClient.Concat(Http2TestClient.Start(), client.Headers(1, Connect(), endStream: false)));
        await WithinTimeout(idleClock.FirstPause);

        connection.Send(Http2TestClient.Frame(new Http2RstStreamFrame(1, Http2ErrorCode.Cancel)));
        connection.Send([]);
        await WithinTimeout(serving);

        Assert.IsFalse(idleClock.IsPaused);
        Assert.IsFalse(Http2TestClient.Responses(connection.WrittenBytes).ContainsKey(1));
    }

    [TestMethod]
    public async Task ClientResetCancel_WhileTheEchoWaitsForWindow_EndsTheSessionWithNoCloseAndNoEndStream()
    {
        var client = new Http2TestClient();
        var run = await ServeAsync(
            Server(),
            Http2TestClient.Concat(
                Http2TestClient.Start(new Http2Setting(Http2SettingIdentifier.InitialWindowSize, 4)),
                client.Headers(1, Connect(), endStream: false),
                Data(1, Masked(0x81, "Hello")),
                Http2TestClient.Frame(new Http2RstStreamFrame(1, Http2ErrorCode.Cancel))));

        var response = Http2TestClient.Responses(run.Connection.WrittenBytes)[1];
        Assert.IsFalse(response.EndedOnData);
        CollectionAssert.DoesNotContain(response.Body.ToArray(), (byte)0x88);
    }

    [TestMethod]
    public async Task ClientResetCancel_BeforeAnyMessage_EndsTheSessionWithNoClose()
    {
        var client = new Http2TestClient();
        var run = await ServeAsync(
            Server(),
            Http2TestClient.Concat(
                Http2TestClient.Start(),
                client.Headers(1, Connect(), endStream: false),
                Http2TestClient.Frame(new Http2RstStreamFrame(1, Http2ErrorCode.Cancel))));

        var response = Http2TestClient.Responses(run.Connection.WrittenBytes)[1];
        Assert.IsFalse(response.EndedOnData);
        CollectionAssert.DoesNotContain(response.Body.ToArray(), (byte)0x88);
    }

    [TestMethod]
    public async Task EchoThatCannotBeWritten_BecauseTheClientEndedBeforeGrantingWindow_ResetsTheStreamCancel()
    {
        var client = new Http2TestClient();
        var run = await ServeAsync(
            Server(),
            Http2TestClient.Concat(
                Http2TestClient.Start(new Http2Setting(Http2SettingIdentifier.InitialWindowSize, 4)),
                client.Headers(1, Connect(), endStream: false),
                Data(1, Masked(0x81, "Hello"), endStream: true)));

        var response = Http2TestClient.Responses(run.Connection.WrittenBytes)[1];
        Assert.IsFalse(response.EndedOnData);
        Assert.AreEqual(Http2ErrorCode.Cancel, response.ResetCode);
    }

    [TestMethod]
    public async Task Challenge_OnA200_IsCarriedInTheAnswer()
    {
        var policy = new UnitTestAuthenticationPolicy(_ => new HttpAuthenticationVerdict(HttpAuthenticationOutcome.Proceed, ["Negotiate token"], null));

        var run = await ServeAsync(Server(policy: policy), Session(1, Connect(), Close(1000)));

        var response = Http2TestClient.Responses(run.Connection.WrittenBytes)[1];
        Assert.AreEqual("Negotiate token", response.Fields.Single(field => field.Name == "www-authenticate").Value);
    }

    [TestMethod]
    public async Task HeadTimeoutPastTheLongestTimer_IsNotArmed()
    {
        var connection = new InMemoryConnection([Session(1, Connect(), Close(1000))]);
        var context = Context(new RecordingExchangeLog(), new ManualTimeProvider(Now), TestContext.CancellationToken, ExchangeLimits.Default with { HeadTimeout = TimeSpan.FromDays(60) });

        await WithinTimeout(Server().ServeAsync(connection, context));

        Assert.IsTrue(Http2TestClient.Responses(connection.WrittenBytes)[1].EndedOnData);
    }

    [TestMethod]
    public async Task WssListener_ExpectsSchemeHttpsOnTheConnect()
    {
        var fields = Connect().Select(field => field.Name == ":scheme" ? new HpackHeaderField(":scheme", "https") : field);
        var connection = new InMemoryConnection([Session(1, fields, Close(1000))]);
        var context = new ExchangeContext(
            1,
            new ListenUrl("wss", "127.0.0.1", 18301).WithBoundPort(18301),
            new System.Net.IPEndPoint(System.Net.IPAddress.Loopback, 18301),
            new System.Net.IPEndPoint(System.Net.IPAddress.Loopback, 50000),
            new RecordingExchangeLog(),
            new ManualTimeProvider(Now),
            TestContext.CancellationToken);

        await WithinTimeout(Server().ServeAsync(connection, context));

        Assert.AreEqual("200", Http2TestClient.Responses(connection.WrittenBytes)[1].Status);
    }

    [TestMethod]
    public async Task ShutdownDuringTheSession_EndsItWithNoMoreWritten()
    {
        using var shutdown = CancellationTokenSource.CreateLinkedTokenSource(TestContext.CancellationToken);
        var client = new Http2TestClient();
        var connection = new InMemoryConnection(
            [Http2TestClient.Concat(Http2TestClient.Start(), client.Headers(1, Connect(), endStream: false))],
            peerHalfClosesWhenExhausted: false);
        var serving = Server().ServeAsync(connection, Context(new RecordingExchangeLog(), new ManualTimeProvider(Now), shutdown.Token) with { ShutdownToken = shutdown.Token });
        await WaitUntilAsync(() => Http2TestClient.Responses(connection.WrittenBytes).ContainsKey(1));

        await shutdown.CancelAsync();
        await Assert.ThrowsAsync<OperationCanceledException>(() => WithinTimeout(serving));

        Assert.IsFalse(Http2TestClient.Responses(connection.WrittenBytes)[1].EndedOnData);
    }

    // BL-2910: the idle timeout and the maximum duration cancel the exchange with no shutdown (ADR-0059).
    [TestMethod]
    public async Task ExchangeCancelledForALimit_DuringTheSession_SaysClose1001InOneDataFrameEndingTheStream()
    {
        using var exchange = CancellationTokenSource.CreateLinkedTokenSource(TestContext.CancellationToken);
        var client = new Http2TestClient();
        var connection = new InMemoryConnection(
            [Http2TestClient.Concat(Http2TestClient.Start(), client.Headers(1, Connect(), endStream: false))],
            peerHalfClosesWhenExhausted: false);
        var serving = Server().ServeAsync(connection, Context(new RecordingExchangeLog(), new ManualTimeProvider(Now), exchange.Token));
        await WaitUntilAsync(() => Http2TestClient.Responses(connection.WrittenBytes).ContainsKey(1));

        await exchange.CancelAsync();
        await WithinTimeout(serving);

        var dataFrames = Http2TestClient.Frames(connection.WrittenBytes).OfType<Http2DataFrame>().ToArray();
        Assert.HasCount(1, dataFrames);
        Assert.IsTrue(dataFrames[0] is { StreamId: 1, EndStream: true, Data: [0x88, 0x02, 0x03, 0xE9] });
    }

    // BL-3040: the session's token is cancelled while it waits for the client, before the server can read on, so no
    // client reset or end of connection races the cancellation.
    [TestMethod]
    public async Task StreamTokenCancelledDuringTheSession_IsNotedAndEndsItWithNoEndStreamAndNoResetCancel()
    {
        using var sessionEnd = CancellationTokenSource.CreateLinkedTokenSource(TestContext.CancellationToken);
        var client = new Http2TestClient();
        var afterPreface = Http2TestClient.Start()[Http2TestClient.Preface.Length..];
        var connection = new InMemoryConnection([Http2TestClient.Concat(afterPreface, client.Headers(1, Connect(), endStream: false))]);
        var log = new RecordingExchangeLog();
        var context = Context(log, new ManualTimeProvider(Now), TestContext.CancellationToken);
        var sessionContext = context with { CancellationToken = sessionEnd.Token, ShutdownToken = sessionEnd.Token };
        var contentStore = new ContentStore(Root, StandardFileSystem(), new ContentExposureOptions());
        var handler = new WebSocketHttp2Connection(
            sessionContext,
            contentStore,
            new AnonymousAuthenticationPolicy().StartHttpConnection(null),
            new WebSocketHandshakePolicy(sessionContext, contentStore, true, new WebSocketSubprotocolSet([]), false));
        var cancelling = new CancellingSessionHandler(handler, sessionEnd);

        await WithinTimeout(new Http2ConnectionServer(handler, context, connection, [cancelling]).ServeAsync());

        Assert.IsTrue(cancelling.WasCancelledDuringTheSession);
        Assert.Contains("The stream or the connection ended before the session did.", log.Notes);
        var response = Http2TestClient.Responses(connection.WrittenBytes)[1];
        Assert.AreEqual("200", response.Status);
        Assert.IsFalse(response.EndedOnData);
        Assert.AreNotEqual(Http2ErrorCode.Cancel, response.ResetCode);
    }

    [TestMethod]
    public void CreateRedactor_WithHttp2_WithholdsTheTunnelsDataAndMasksTheUpgradeCredentials()
    {
        Assert.IsInstanceOfType<WebSocketConnectionBytesRedactor>(Server().CreateRedactor(new ExchangeRedactionContext(1, "ws")));
        Assert.IsInstanceOfType<WebSocketUpgradeHeadBytesRedactor>(Server(servesHttp2: false).CreateRedactor(new ExchangeRedactionContext(1, "ws")));
    }

    private static void AssertRefusal(Run run, string status, params (string Name, string Value)[] fields)
    {
        var response = Http2TestClient.Responses(run.Connection.WrittenBytes)[1];
        Assert.AreEqual(status, response.Status);
        Assert.IsTrue(response.EndedOnHeaders);
        Assert.AreEqual("0", response.Fields.Single(field => field.Name == "content-length").Value);
        Assert.AreEqual("surl", response.Fields.Single(field => field.Name == "server").Value);
        foreach (var (name, value) in fields)
        {
            Assert.AreEqual(value, response.Fields.Single(field => field.Name == name).Value);
        }

        Assert.IsEmpty(response.Body);
    }

    private static HpackHeaderField[] Connect(params (string Name, string Value)[] extra) => ConnectAt("/", extra);

    private static void AssertBytes(byte[] expected, byte[] actual) => CollectionAssert.AreEqual(expected, actual);

    private static HpackHeaderField[] ConnectAt(string path, params (string Name, string Value)[] extra) =>
    [
        new(":method", "CONNECT"),
        new(":protocol", "websocket"),
        new(":scheme", "http"),
        new(":path", path),
        new(":authority", "127.0.0.1:18301"),
        new("sec-websocket-version", "13"),
        .. extra.Select(field => new HpackHeaderField(field.Name, field.Value)),
    ];

    private static WsProtocolServer Server(
        bool echo = true, IAuthenticationPolicy? policy = null, WebSocketSubprotocolSet? subprotocols = null, bool required = false, bool servesHttp2 = true) => new(
        new ContentStore(Root, StandardFileSystem(), new ContentExposureOptions()),
        policy ?? new AnonymousAuthenticationPolicy(),
        echo,
        subprotocols ?? new WebSocketSubprotocolSet([]),
        required,
        servesHttp2);

    private static byte[] Data(int streamId, byte[] bytes, bool endStream = false) => Http2TestClient.Frame(new Http2DataFrame(streamId, bytes, endStream));

    // The connection start, the CONNECT on the stream, the WebSocket frames as DATA and the client's END_STREAM.
    private static byte[] Session(int streamId, IEnumerable<HpackHeaderField> fields, params byte[][] webSocketFrames)
    {
        var client = new Http2TestClient();

        return Http2TestClient.Concat(
            Http2TestClient.Start(),
            client.Headers(streamId, fields, endStream: false),
            Http2TestClient.Concat([.. webSocketFrames.Select(frame => Data(streamId, frame))]),
            Data(streamId, [], endStream: true));
    }

    private async Task<Run> ServeAsync(WsProtocolServer server, byte[] clientBytes, ScriptedFaultPlan? plan = null)
    {
        var connection = new InMemoryConnection([clientBytes]);
        var log = new RecordingExchangeLog();
        var events = new RecordingSurlEventPublisher();
        var context = Context(log, new ManualTimeProvider(Now), TestContext.CancellationToken) with { Events = events };
        context = plan is null ? context : context with { Faults = plan };

        await WithinTimeout(server.ServeAsync(connection, context));

        return new Run(connection, log, events);
    }

    private sealed record Run(InMemoryConnection Connection, RecordingExchangeLog Log, RecordingSurlEventPublisher Events);

    // Runs the handler up to its first wait, then cancels its session token on the same thread. Cancel, not
    // CancelAsync: the waiting read is cancelled before this returns to the server's read loop.
    private sealed class CancellingSessionHandler(IHttp2ExtendedConnectHandler inner, CancellationTokenSource sessionEnd) : IHttp2ExtendedConnectHandler
    {
        public bool WasCancelledDuringTheSession { get; private set; }

        public string Protocol => inner.Protocol;

        public Task ServeSessionAsync(Http2ExtendedConnectSession session, CancellationToken cancellationToken)
        {
            var serving = inner.ServeSessionAsync(session, sessionEnd.Token);
            WasCancelledDuringTheSession = !serving.IsCompleted;
            sessionEnd.Cancel();

            return serving;
        }
    }

    // A subprotocol that answers every message with the text "greeting".
    private sealed class GreetingSubprotocol(string name) : IWebSocketSubprotocol
    {
        public string Name => name;

        public IWebSocketSubprotocolSession StartSession(WebSocketSubprotocolContext context) => new Session(context);

        private sealed class Session(WebSocketSubprotocolContext context) : IWebSocketSubprotocolSession
        {
            public Task ReceiveMessageAsync(WebSocketMessage message, CancellationToken cancellationToken) => context.Sender.SendTextAsync("greeting");

            public string RedactMessage(string text) => text;

            public void Dispose()
            {
            }
        }
    }
}
