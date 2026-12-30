using System.Net;
using Surl.Content;
using Surl.Http3;
using Surl.Protocol.Abstractions;
using Surl.WebSocket;
using static Surl.Protocol.Ws.ClientFrames;
using static Surl.Protocol.Ws.WsServerHarness;

namespace Surl.Protocol.Ws;

/// <summary>
/// A WebSocket opened by HTTP/3 extended <c>CONNECT</c> (RFC 9220 section 3, RFC 9114; ADR-0227 decisions 1, 2 and 4). The
/// client is the in-memory QUIC and HTTP/3 test client, its <c>HEADERS</c> and <c>DATA</c> frames written by hand from the
/// RFCs' own pseudo-header fields, and its WebSocket frames are RFC 6455 section 5.7's masked examples. Upstream curl
/// 8.21.0 cannot send an extended <c>CONNECT</c> (ADR-0227, "Measured"), so every expected byte comes from the specification.
/// </summary>
[TestClass]
public sealed class WsHttp3Tests
{
    private const ulong H3MessageError = 0x10e;
    private const ulong H3RequestCancelled = 0x10c;

    private static readonly byte[] EchoedHello = [0x81, 0x05, .. "Hello"u8];

    private static readonly byte[] CloseEchoed1000 = [0x88, 0x02, 0x03, 0xE8];

    private static readonly HttpAuthenticationVerdict Challenge = new(HttpAuthenticationOutcome.Challenge, ["Basic realm=\"surl\""], null);

    private static readonly HttpAuthenticationVerdict Forbidden = new(HttpAuthenticationOutcome.Forbidden, [], null);

    public TestContext TestContext { get; set; } = null!;

    private CancellationToken Token => TestContext.CancellationToken;

    [TestMethod]
    public async Task ExtendedConnect_WithEcho_Answers200AndEchoesAMaskedTextFrameUnmasked()
    {
        var run = await StartAsync();

        run.Send(0, Connect(), Data(Masked(0x81, "Hello")), Data(Close(1000)));
        await run.WaitUntilEndedAsync(0);

        var response = run.Client.Response(0);
        Assert.AreEqual("200", response.Status);
        CollectionAssert.AreEqual(new[] { ":status", "date", "server" }, response.Fields.Select(field => field.Name).ToArray());
        Assert.AreEqual("Mon, 28 Sep 2026 12:00:00 GMT", response.Fields.Single(field => field.Name == "date").Value);
        CollectionAssert.AreEqual((byte[])[.. EchoedHello, .. CloseEchoed1000], response.Body.ToArray());
        Assert.IsTrue(response.Fin);
        Assert.IsNull(run.Client.ResetCode(0));
        Assert.Contains("WebSocket extended CONNECT accepted for /, echoing", run.Log.Notes);
    }

    [TestMethod]
    public async Task ExtendedConnect_SendsEnableConnectProtocolInTheServersSettings()
    {
        var run = await StartAsync();

        await run.Client.UntilAsync(() => run.Client.StreamSent(Http3TestQuicClient.ServerControlStreamId).Data.Length >= 12, Token);

        // Control stream type 0x00; SETTINGS (0x04), 9 bytes: MAX_FIELD_SECTION_SIZE (0x06) 1048576, ENABLE_CONNECT_PROTOCOL (0x08) 1, H3_DATAGRAM (0x33) 1.
        Assert.AreEqual("00" + "0409" + "0680100000" + "0801" + "3301", Convert.ToHexString(run.Client.StreamSent(Http3TestQuicClient.ServerControlStreamId).Data));
    }

    [TestMethod]
    public async Task TwoWebSocketsOnTwoStreams_AreServedIndependently()
    {
        var run = await StartAsync();

        run.Send(0, Connect());
        run.Send(4, Connect());
        run.SendMore(4, Data(Masked(0x81, "four")), Data(Close(1000)));
        run.SendMore(0, Data(Masked(0x81, "zero")), Data(Close(1000)));
        await run.WaitUntilEndedAsync(0);
        await run.WaitUntilEndedAsync(4);

        CollectionAssert.AreEqual((byte[])[0x81, 0x04, .. "zero"u8, .. CloseEchoed1000], run.Client.Response(0).Body.ToArray());
        CollectionAssert.AreEqual((byte[])[0x81, 0x04, .. "four"u8, .. CloseEchoed1000], run.Client.Response(4).Body.ToArray());
    }

    [TestMethod]
    public async Task SubprotocolOffered_IsChosenNamedIn200AndAnswersTheMessages()
    {
        var run = await StartAsync(subprotocols: new WebSocketSubprotocolSet([new GreetingSubprotocol("b")]));

        run.Send(0, Connect(("sec-websocket-protocol", "a, b")), Data(Masked(0x81, "hi")), Data(Close(1000)));
        await run.WaitUntilEndedAsync(0);

        var response = run.Client.Response(0);
        Assert.AreEqual("200", response.Status);
        Assert.AreEqual("b", response.Fields.Single(field => field.Name == "sec-websocket-protocol").Value);
        CollectionAssert.AreEqual((byte[])[0x81, 0x08, .. "greeting"u8, .. CloseEchoed1000], response.Body.ToArray());
        Assert.AreEqual("b", run.Events.Events.OfType<WebSocketSubprotocolEvent>().Single().Subprotocol);
    }

    [TestMethod]
    public async Task OpenedEvent_NamesHttpVersion3ThePathAndTheSubprotocol()
    {
        var run = await StartAsync(subprotocols: new WebSocketSubprotocolSet([new GreetingSubprotocol("b")]));

        run.Send(0, ConnectAt("/chat?x=1", ("sec-websocket-protocol", "b")), Data(Close(1000)));
        await run.WaitUntilEndedAsync(0);

        Assert.AreEqual(new WebSocketOpenedEvent(1, "https", null, "3", "/chat", "b"), run.Events.Events.OfType<WebSocketOpenedEvent>().Single());
    }

    [TestMethod]
    public async Task ServedPath_IsSentAsOneBinaryMessageThenAnEmptyClose()
    {
        var run = await StartAsync(echo: false);

        // The client closes only once the file has arrived: a CLOSE already waiting is answered before the file is sent.
        run.Send(0, ConnectAt("/chat"));
        await run.Client.UntilAsync(() => run.Client.Response(0).Body.Count >= 6, Token);
        run.SendMore(0, Data(Close(1000)));
        await run.WaitUntilEndedAsync(0);

        var response = run.Client.Response(0);
        Assert.AreEqual("200", response.Status);
        Assert.StartsWith("\u0082\u0004chat", Latin1([.. response.Body]));
        Assert.Contains("WebSocket extended CONNECT accepted for /chat", run.Log.Notes);
    }

    [TestMethod]
    public async Task SecWebSocketKey_IsIgnored_And200CarriesNoAcceptConnectOrUpgrade()
    {
        var run = await StartAsync();

        run.Send(0, Connect(("sec-websocket-key", "dGhlIHNhbXBsZSBub25jZQ==")), Data(Close(1000)));
        await run.WaitUntilEndedAsync(0);

        var names = run.Client.Response(0).Fields.Select(field => field.Name).ToArray();
        CollectionAssert.DoesNotContain(names, "sec-websocket-accept");
        CollectionAssert.DoesNotContain(names, "connection");
        CollectionAssert.DoesNotContain(names, "upgrade");
    }

    [TestMethod]
    public async Task ClientFinWithNoClose_EndsTheSessionAndTheStream()
    {
        var run = await StartAsync();

        run.Send(0, Connect(), Data(Masked(0x81, "Hello")));
        run.Client.Send(0, [], fin: true);
        await run.WaitUntilEndedAsync(0);

        var response = run.Client.Response(0);
        CollectionAssert.AreEqual(EchoedHello, response.Body.ToArray());
        Assert.IsTrue(response.Fin);
    }

    [TestMethod]
    public async Task ClientReset_EndsTheSessionWithNoCloseAndNoFin()
    {
        var run = await StartAsync();
        run.Send(0, Connect());
        await run.Client.UntilAsync(() => run.Client.StreamSent(0).Data.Length > 0, Token);

        run.Client.Reset(0);
        await run.Watcher.Ended.Task.WaitAsync(TimeSpan.FromSeconds(30), Token);
        await run.Client.UntilAsync(() => true, Token);

        Assert.IsFalse(run.Client.StreamSent(0).Fin);
        Assert.IsNull(run.Client.ResetCode(0));
        CollectionAssert.DoesNotContain(run.Client.Response(0).Body.ToArray(), (byte)0x88);
    }

    [TestMethod]
    public async Task SessionThatFailsToWrite_IsGivenUpOnAndResetRequestCancelled()
    {
        var run = await StartAsync(subprotocols: new WebSocketSubprotocolSet([new FailingSubprotocol("b")]));

        run.Send(0, Connect(("sec-websocket-protocol", "b")), Data(Masked(0x81, "hi")));
        await run.Client.UntilAsync(() => run.Client.ResetCode(0) is not null, Token);

        Assert.AreEqual(H3RequestCancelled, run.Client.ResetCode(0));
        Assert.IsFalse(run.Client.StreamSent(0).Fin);
    }

    [TestMethod]
    public async Task ShutdownDuringTheSession_EndsItWithNoFin()
    {
        var run = await StartAsync();
        run.Send(0, Connect());
        await run.Client.UntilAsync(() => run.Client.StreamSent(0).Data.Length > 0, Token);

        await run.Shutdown.CancelAsync();
        await run.Watcher.Ended.Task.WaitAsync(TimeSpan.FromSeconds(30), Token);
        await run.Client.UntilAsync(() => true, Token);

        Assert.IsFalse(run.Client.StreamSent(0).Fin);
    }

    // BL-2968: the stream's token is cancelled and the read throws, with no race against the connection's own end.
    [TestMethod]
    public async Task StreamTokenCancelledDuringTheSession_IsNotedAndEndsItWithNoFinAndNoReset()
    {
        using var sessionEnd = CancellationTokenSource.CreateLinkedTokenSource(Token);
        var run = await StartAsync(sessionEnd: sessionEnd);
        run.Send(0, Connect());
        await run.Client.UntilAsync(() => run.Client.StreamSent(0).Data.Length > 0, Token);

        await sessionEnd.CancelAsync();
        await run.Watcher.Ended.Task.WaitAsync(TimeSpan.FromSeconds(30), Token);
        await run.Client.UntilAsync(() => true, Token);

        Assert.Contains("The stream or the connection ended before the session did.", run.Log.Notes);
        Assert.IsFalse(run.Client.StreamSent(0).Fin);
        Assert.IsNull(run.Client.ResetCode(0));
    }

    // BL-2910: the idle timeout and the maximum duration cancel the exchange with no shutdown (ADR-0059).
    [TestMethod]
    public async Task ExchangeCancelledForALimit_DuringTheSession_SaysClose1001AndEndsTheStream()
    {
        var run = await StartAsync();
        run.Send(0, Connect());
        await run.Client.UntilAsync(() => run.Client.StreamSent(0).Data.Length > 0, Token);
        var before = run.Client.StreamSent(0).Data.Length;

        await run.Exchange.CancelAsync();
        await run.Watcher.Ended.Task.WaitAsync(TimeSpan.FromSeconds(30), Token);
        await run.Client.UntilAsync(() => true, Token);

        var sent = run.Client.StreamSent(0);
        Assert.IsTrue(sent.Fin, "The stream was not ended with FIN.");
        CollectionAssert.AreEqual(new byte[] { 0x88, 0x02, 0x03, 0xE9 }, run.Client.Response(0).Body.ToArray());
        Assert.IsGreaterThan(before, sent.Data.Length);
    }

    [TestMethod]
    public async Task ChosenCloseRule_Is200ThenTheCloseAndFin()
    {
        var rule = new FaultRule("f1", FaultKind.Error) { Reply = "1013 try later" };
        var run = await StartAsync(plan: new ScriptedFaultPlan(rule));

        run.Send(0, Connect(("sec-websocket-protocol", "a")));
        await run.WaitUntilEndedAsync(0);

        var response = run.Client.Response(0);
        Assert.AreEqual("200", response.Status);
        CollectionAssert.AreEqual((byte[])[0x88, 0x0B, 0x03, 0xF5, .. "try later"u8], response.Body.ToArray());
        Assert.IsTrue(response.Fin);
        Assert.AreEqual(new FaultAppliedEvent("f1", FaultKind.Error, FaultStage.Command, 1, "/"), run.Events.Events.OfType<FaultAppliedEvent>().Single());
        Assert.IsEmpty(run.Events.Events.OfType<WebSocketOpenedEvent>().ToList());
    }

    [TestMethod]
    public async Task DropRule_ResetsTheStreamRequestCancelledWithNoAnswer()
    {
        var run = await StartAsync(plan: new ScriptedFaultPlan(new FaultRule("f1", FaultKind.Drop)));

        run.Send(0, Connect());
        await run.Client.UntilAsync(() => run.Client.ResetCode(0) is not null, Token);

        Assert.AreEqual(H3RequestCancelled, run.Client.ResetCode(0));
        Assert.IsEmpty(run.Client.StreamSent(0).Data);
    }

    [TestMethod]
    public async Task SchemeNotHttps_IsAStreamErrorMessageError()
    {
        var run = await StartAsync();

        run.Send(0, Connect().Select(field => field.Name == ":scheme" ? (":scheme", "http") : field).ToArray());
        await run.Client.UntilAsync(() => run.Client.ResetCode(0) is not null, Token);

        Assert.AreEqual(H3MessageError, run.Client.ResetCode(0));
        Assert.Contains("Extended CONNECT refused: :scheme http is not https, the scheme of HTTP/3 (RFC 9220 section 3).", run.Log.Notes);
    }

    [TestMethod]
    [DataRow(":path", DisplayName = "no :path")]
    [DataRow(":authority", DisplayName = "no :authority")]
    [DataRow(":scheme", DisplayName = "no :scheme")]
    public async Task MissingPseudoHeaderField_IsAStreamErrorMessageError(string missing)
    {
        var run = await StartAsync();

        run.Send(0, Connect().Where(field => field.Name != missing).ToArray());
        await run.Client.UntilAsync(() => run.Client.ResetCode(0) is not null, Token);

        Assert.AreEqual(H3MessageError, run.Client.ResetCode(0));
    }

    [TestMethod]
    [DataRow("connection", "Upgrade")]
    [DataRow("upgrade", "websocket")]
    public async Task ConnectionSpecificField_IsAStreamErrorMessageError(string name, string value)
    {
        var run = await StartAsync();

        run.Send(0, Connect((name, value)));
        await run.Client.UntilAsync(() => run.Client.ResetCode(0) is not null, Token);

        Assert.AreEqual(H3MessageError, run.Client.ResetCode(0));
    }

    [TestMethod]
    public async Task UnknownProtocol_Is501()
    {
        var run = await StartAsync();

        run.Send(0, Connect().Select(field => field.Name == ":protocol" ? (":protocol", "other") : field).ToArray());
        await run.WaitUntilEndedAsync(0);

        Assert.AreEqual("501", run.Client.Response(0).Status);
    }

    [TestMethod]
    [DataRow(new string[0], DisplayName = "missing")]
    [DataRow(new[] { "12" }, DisplayName = "wrong")]
    [DataRow(new[] { "13", "13" }, DisplayName = "twice")]
    public async Task SecWebSocketVersion_NotExactlyOne13_Is426WithVersion13(string[] versions)
    {
        var run = await StartAsync();

        run.Send(0, Connect().Where(field => field.Name != "sec-websocket-version").Concat(versions.Select(value => ("sec-websocket-version", value))).ToArray());
        await run.WaitUntilEndedAsync(0);

        AssertRefusal(run, "426", "sec-websocket-version: 13");
    }

    [TestMethod]
    public async Task LoginChallenged_Is401WithTheChallenge()
    {
        var run = await StartAsync(policy: new UnitTestAuthenticationPolicy(_ => Challenge));

        run.Send(0, Connect());
        await run.WaitUntilEndedAsync(0);

        AssertRefusal(run, "401", "www-authenticate: Basic realm=\"surl\"");
    }

    [TestMethod]
    public async Task LoginForbidden_Is403()
    {
        var run = await StartAsync(policy: new UnitTestAuthenticationPolicy(_ => Forbidden));

        run.Send(0, Connect());
        await run.WaitUntilEndedAsync(0);

        AssertRefusal(run, "403");
    }

    [TestMethod]
    public async Task LoginProceeding_JudgesTheOpeningAsAGetOfThePathWithItsFields()
    {
        var policy = new UnitTestAuthenticationPolicy(_ => new HttpAuthenticationVerdict(HttpAuthenticationOutcome.Proceed, [], "alice"));
        var run = await StartAsync(policy: policy);

        run.Send(0, ConnectAt("/chat", ("authorization", "Basic YTpi")), Data(Close(1000)));
        await run.WaitUntilEndedAsync(0);

        var judged = policy.JudgedRequests.Single();
        Assert.AreEqual("GET", judged.Method);
        Assert.AreEqual("/chat", judged.Target);
        Assert.IsFalse(judged.IsWrite);
        Assert.IsTrue(judged.Fields.Any(field => field is { Key: "authorization", Value: "Basic YTpi" }));
        Assert.AreEqual("alice", run.Events.Events.OfType<WebSocketOpenedEvent>().Single().Account);
    }

    [TestMethod]
    public async Task Challenge_OnA200_IsCarriedInTheAnswer()
    {
        var policy = new UnitTestAuthenticationPolicy(_ => new HttpAuthenticationVerdict(HttpAuthenticationOutcome.Proceed, ["Negotiate token"], null));
        var run = await StartAsync(policy: policy);

        run.Send(0, Connect(), Data(Close(1000)));
        await run.WaitUntilEndedAsync(0);

        Assert.AreEqual("Negotiate token", run.Client.Response(0).Fields.Single(field => field.Name == "www-authenticate").Value);
    }

    [TestMethod]
    public async Task PathNotServed_Is404()
    {
        var run = await StartAsync(echo: false);

        run.Send(0, ConnectAt("/nothing"));
        await run.WaitUntilEndedAsync(0);

        AssertRefusal(run, "404");
    }

    [TestMethod]
    [DataRow("a b", false, DisplayName = "not a token list")]
    [DataRow("a", true, DisplayName = "names none served, required")]
    public async Task BadSubprotocolOffer_Is400(string offer, bool required)
    {
        var run = await StartAsync(subprotocols: new WebSocketSubprotocolSet([new GreetingSubprotocol("b")]), required: required);

        run.Send(0, Connect(("sec-websocket-protocol", offer)));
        await run.WaitUntilEndedAsync(0);

        AssertRefusal(run, "400");
    }

    [TestMethod]
    public async Task Handler_NamesItsProtocolAndClaimsNoStreams()
    {
        var run = await StartAsync();

        Assert.AreEqual("websocket", run.Handler.Protocol);
        Assert.IsNull(run.Handler.BidirectionalStreamSignal);
        Assert.IsNull(run.Handler.UnidirectionalStreamType);
        await run.Handler.ServeStreamWithoutSessionAsync(null!, Token);
    }

    // The hold is on a clock nobody advances, so only the client's abandoning the stream can end it.
    [TestMethod]
    [DataRow(false, DisplayName = "RESET_STREAM")]
    [DataRow(true, DisplayName = "STOP_SENDING")]
    public async Task ClientAbandonsAStreamHeldByAFaultDelay_EndsTheHandlerWithNothingWrittenOnTheStream(bool stopsSending)
    {
        var rule = new FaultRule("f1", FaultKind.Delay) { Stage = FaultStage.Command, DelayMilliseconds = 500 };
        var idleClock = new RecordingIdleClock();
        var run = await StartAsync(plan: new ScriptedFaultPlan(rule), idleClock: idleClock);
        run.Send(0, Connect());
        await idleClock.FirstPause.WaitAsync(TimeSpan.FromSeconds(30), Token);

        if (stopsSending)
        {
            run.Client.StopSending(0);
        }
        else
        {
            run.Client.Reset(0);
        }

        await run.Watcher.Ended.Task.WaitAsync(TimeSpan.FromSeconds(30), Token);

        Assert.IsFalse(idleClock.IsPaused);
        Assert.IsEmpty(run.Client.StreamSent(0).Data);
        Assert.Contains("The client abandoned the stream during a fault rule's hold.", run.Log.Notes);
        Assert.IsFalse(run.Log.Notes.Any(note => note.Contains("threw", StringComparison.Ordinal)));
    }

    // A login being judged ends only with the exchange, so abandoning a stream never cuts a refusal delay short.
    [TestMethod]
    public async Task ClientResetsAStreamWhoseLoginIsBeingJudged_DoesNotCancelTheLogin()
    {
        var session = new HeldAuthenticationSession();
        var run = await StartAsync(session: session);
        run.Send(0, Connect());
        await session.Started.Task.WaitAsync(TimeSpan.FromSeconds(30), Token);

        run.Client.Reset(0);
        run.Send(4, Connect().Select(field => field.Name == ":protocol" ? (":protocol", "other") : field).ToArray());
        await run.WaitUntilEndedAsync(4);

        Assert.IsFalse(session.Token.IsCancellationRequested);
        Assert.IsFalse(run.Watcher.Ended.Task.IsCompleted);
        session.Verdict.SetResult(Forbidden);
        await run.Watcher.Ended.Task.WaitAsync(TimeSpan.FromSeconds(30), Token);
    }

    [TestMethod]
    public async Task Handler_GivenNothing_ThrowsArgumentNull()
    {
        var run = await StartAsync();
        var store = new ContentStore(Root, StandardFileSystem(), new ContentExposureOptions());
        var session = new AnonymousAuthenticationPolicy().StartHttpConnection(null);
        var subprotocols = new WebSocketSubprotocolSet([]);

        await Assert.ThrowsExactlyAsync<ArgumentNullException>(() => run.Handler.ServeSessionAsync(null!, Token));
        Assert.ThrowsExactly<ArgumentNullException>(() => new WebSocketHttp3ExtendedConnectHandler(null!, store, session, true, subprotocols, false));
        Assert.ThrowsExactly<ArgumentNullException>(() => new WebSocketHttp3ExtendedConnectHandler(run.Context, null!, session, true, subprotocols, false));
        Assert.ThrowsExactly<ArgumentNullException>(() => new WebSocketHttp3ExtendedConnectHandler(run.Context, store, null!, true, subprotocols, false));
        Assert.ThrowsExactly<ArgumentNullException>(() => new WebSocketHttp3ExtendedConnectHandler(run.Context, store, session, true, null!, false));
    }

    private static void AssertRefusal(Run run, string status, params string[] fields)
    {
        var response = run.Client.Response(0);
        Assert.AreEqual(status, response.Status);
        Assert.IsTrue(response.Fin);
        Assert.IsEmpty(response.Body);
        Assert.Contains("content-length: 0", response.RegularFields);
        Assert.Contains("server: surl", response.RegularFields);
        foreach (var field in fields)
        {
            Assert.Contains(field, response.RegularFields);
        }
    }

    private static (string Name, string Value)[] Connect(params (string Name, string Value)[] extra) => ConnectAt("/", extra);

    private static (string Name, string Value)[] ConnectAt(string path, params (string Name, string Value)[] extra) =>
    [
        (":method", "CONNECT"),
        (":protocol", "websocket"),
        (":scheme", "https"),
        (":authority", "127.0.0.1:18301"),
        (":path", path),
        ("sec-websocket-version", "13"),
        .. extra,
    ];

    // A WebSocket frame as one HTTP/3 DATA frame.
    private static byte[] Data(byte[] webSocketFrame) => Http3TestQuicClient.Frame(0x00, webSocketFrame);

    private async Task<Run> StartAsync(
        bool echo = true,
        IAuthenticationPolicy? policy = null,
        WebSocketSubprotocolSet? subprotocols = null,
        bool required = false,
        ScriptedFaultPlan? plan = null,
        CancellationTokenSource? sessionEnd = null,
        RecordingIdleClock? idleClock = null,
        IHttpAuthenticationSession? session = null)
    {
        var client = new Http3TestQuicClient();
        var log = new RecordingExchangeLog();
        var events = new RecordingSurlEventPublisher();
        var shutdown = CancellationTokenSource.CreateLinkedTokenSource(Token);

        // As the engine does: a shutdown cancels the exchange too, but a limit cancels the exchange alone.
        var exchange = CancellationTokenSource.CreateLinkedTokenSource(shutdown.Token);
        var clock = new ManualTimeProvider(Now);
        var context = new ExchangeContext(
            1,
            new ListenUrl("https", "127.0.0.1", 18301).WithBoundPort(18301),
            new IPEndPoint(IPAddress.Loopback, 18301),
            new IPEndPoint(IPAddress.Loopback, 50000),
            log,
            clock,
            exchange.Token)
        {
            Limits = ExchangeLimits.Default,
            Events = events,
            ShutdownToken = shutdown.Token,
        };
        context = plan is null ? context : context with { Faults = plan };
        context = idleClock is null ? context : context with { IdleClock = idleClock };
        // Given sessionEnd, the handler reads under it alone, so cancelling it leaves the connection serving.
        var sessionContext = sessionEnd is null ? context : context with { CancellationToken = sessionEnd.Token, ShutdownToken = sessionEnd.Token };
        var handler = new WebSocketHttp3ExtendedConnectHandler(
            sessionContext,
            new ContentStore(Root, StandardFileSystem(), new ContentExposureOptions()),
            session ?? (policy ?? new AnonymousAuthenticationPolicy()).StartHttpConnection(null),
            echo,
            subprotocols ?? new WebSocketSubprotocolSet([]),
            required);
        var watcher = new SessionEndWatcher(handler, sessionEnd?.Token);
        _ = client.Serve(new Http3ConnectionServer(new UnreachableRequestHandler(), new Http3ServerOptions { ExtendedConnectHandlers = [watcher] }, context), clock, Token, maxDatagramFrameSize: 1200);
        await client.OpenAsync(Token);

        return new Run(client, log, events, watcher, handler, context, shutdown, Token, exchange);
    }

    private sealed record Run(
        Http3TestQuicClient Client,
        RecordingExchangeLog Log,
        RecordingSurlEventPublisher Events,
        SessionEndWatcher Watcher,
        WebSocketHttp3ExtendedConnectHandler Handler,
        ExchangeContext Context,
        CancellationTokenSource Shutdown,
        CancellationToken Token,
        CancellationTokenSource Exchange)
    {
        /// <summary>Sends the request <c>HEADERS</c> and then <paramref name="frames"/> on <paramref name="streamId"/>.</summary>
        public void Send(ulong streamId, (string Name, string Value)[] fields, params byte[][] frames) =>
            Client.Send(streamId, [.. Client.Headers(fields), .. frames.SelectMany(frame => frame)]);

        /// <summary>Sends <paramref name="frames"/> on <paramref name="streamId"/>, after what it has sent.</summary>
        public void SendMore(ulong streamId, params byte[][] frames) => Client.Send(streamId, [.. frames.SelectMany(frame => frame)]);

        public async Task WaitUntilEndedAsync(ulong streamId) => await Client.UntilAsync(() => Client.HasEnded(streamId), Token);
    }

    // Judges no login until the test says, and keeps the token it was given.
    private sealed class HeldAuthenticationSession : IHttpAuthenticationSession
    {
        public TaskCompletionSource Started { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public TaskCompletionSource<HttpAuthenticationVerdict> Verdict { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public CancellationToken Token { get; private set; }

        public async ValueTask<HttpAuthenticationVerdict> JudgeAsync(HttpAuthenticationRequest request, CancellationToken cancellationToken)
        {
            Token = cancellationToken;
            Started.TrySetResult();

            return await Verdict.Task.WaitAsync(cancellationToken);
        }
    }

    // Runs the registered handler and says when a session of it has ended, so a test never guesses.
    private sealed class SessionEndWatcher(IHttp3ExtendedConnectHandler inner, CancellationToken? sessionToken) : IHttp3ExtendedConnectHandler
    {
        public TaskCompletionSource Ended { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public string Protocol => inner.Protocol;

        public ulong? BidirectionalStreamSignal => inner.BidirectionalStreamSignal;

        public ulong? UnidirectionalStreamType => inner.UnidirectionalStreamType;

        public async Task ServeSessionAsync(Http3ExtendedConnectSession session, CancellationToken cancellationToken)
        {
            try
            {
                await inner.ServeSessionAsync(session, sessionToken ?? cancellationToken);
            }
            finally
            {
                Ended.TrySetResult();
            }
        }

        public Task ServeStreamWithoutSessionAsync(Http3SessionStream stream, CancellationToken cancellationToken) =>
            inner.ServeStreamWithoutSessionAsync(stream, cancellationToken);
    }

    private sealed class UnreachableRequestHandler : IHttp3RequestStreamHandler
    {
        public Task ServeRequestStreamAsync(Http3RequestStream stream, CancellationToken cancellationToken) =>
            throw new AssertFailedException("An extended CONNECT must not reach the request-stream handler.");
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

    // A subprotocol whose session fails as a broken transport does: the message cannot be answered.
    private sealed class FailingSubprotocol(string name) : IWebSocketSubprotocol
    {
        public string Name => name;

        public IWebSocketSubprotocolSession StartSession(WebSocketSubprotocolContext context) => new Session();

        private sealed class Session : IWebSocketSubprotocolSession
        {
            public Task ReceiveMessageAsync(WebSocketMessage message, CancellationToken cancellationToken) => throw new IOException("the stream is broken");

            public string RedactMessage(string text) => text;

            public void Dispose()
            {
            }
        }
    }
}
