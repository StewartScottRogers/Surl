using System.Net;
using System.Net.Security;
using System.Security.Authentication;
using Surl.Http2;
using Surl.Protocol.Abstractions;
using static Surl.Protocol.HttpProxy.ProxyTestKit;

namespace Surl.Protocol.HttpProxy;

/// <summary>
/// The HTTPS proxy over HTTP/2 (ADR-0088 decision 6 and Amendment 9): a connection whose TLS
/// handshake agreed ALPN <c>h2</c> is served by <c>Surl.Http2</c>'s connection, each stream by
/// <see cref="Http2ProxyStreamHandler"/>. The bytes are the ones pinned upstream curl 8.21.0
/// (the static build with HTTP/2) sent with <c>--proxy-http2</c> to the recorder playing an
/// HTTPS proxy that offered <c>h2,http/1.1</c> (Fixtures/README.md).
/// </summary>
[TestClass]
public sealed class HttpProxyProtocolServerHttp2Tests
{
    private const string OriginResponse = "HTTP/1.1 200 OK\r\nContent-Length: 2\r\n\r\nok";

    // Where curl's bursts end in each recording: what it sent before the proxy's first frames,
    // then (CONNECT) its SETTINGS ACK and the tunnelled GET, then its SETTINGS ACK and GOAWAY.
    private const int ConnectFirstBurstEnd = 105;
    private const int ConnectTunnelledGetEnd = 204;
    private const int ForwardFirstBurstEnd = 132;

    private static readonly TlsSession H2Session =
        new(SslProtocols.Tls12, TlsCipherSuite.TLS_ECDHE_RSA_WITH_AES_256_GCM_SHA384, "h2", null, null);

    public TestContext TestContext { get; set; } = null!;

    [TestMethod]
    [DataRow("https-proxy-h2-connect", "h2")]
    [DataRow("https-proxy-h2-forward", "h2")]
    [DataRow("https-proxy-h2-offered-http11-chosen", "http/1.1")]
    public void Fixtures_ProxyOfferingH2ThenHttp11_CurlAgreesH2OnlyWithProxyHttp2(string fixture, string agreed)
    {
        Assert.AreEqual(agreed, FixtureText(fixture, "alpn.txt").Trim());
        Assert.AreEqual("0", FixtureText(fixture, "exitcode.txt").Trim());
        Assert.AreEqual("ok", FixtureText(fixture, "stdout.bin"));
    }

    [TestMethod]
    public async Task ServeAsync_CurlsConnectStream_Answers200AndRelaysTheTunnelInDataFrames()
    {
        var request = Fixture("https-proxy-h2-connect", "request.bin");
        var origin = Connection(OriginResponse);
        var origins = new InMemoryOriginConnector().ScriptConnection("origin.test", 8080, origin);
        var client = new InteractiveClientConnection(H2Session);
        var log = new RecordingExchangeLog();

        var serving = new HttpProxyProtocolServer(origins).ServeAsync(client, Context(log));
        client.Send(request[..ConnectFirstBurstEnd]);
        await Http2TestClient.WaitUntilAsync(() => Response(client) is { HeaderBlocks.Count: > 0 });
        client.Send(request[ConnectFirstBurstEnd..ConnectTunnelledGetEnd]);
        await Http2TestClient.WaitUntilAsync(() => Response(client) is { EndedOnData: true } && origin.WrittenBytes.Length > 0);
        client.Send(request[ConnectTunnelledGetEnd..]);
        client.HalfClose();
        await serving;

        var response = Response(client)!;
        Assert.AreEqual(Http2FrameType.Settings, Http2TestClient.Frames(client.WrittenBytes)[0].Type);
        CollectionAssert.AreEqual(new[] { ":status" }, response.HeaderBlocks.Single().Select(field => field.Name).ToArray());
        Assert.AreEqual("200", response.Status);
        Assert.AreEqual(OriginResponse, response.BodyText);
        Assert.AreEqual("GET /a HTTP/1.1\r\nHost: origin.test:8080\r\nUser-Agent: curl/8.21.0\r\nAccept: */*\r\n\r\n", Latin1(origin.WrittenBytes));
        Assert.AreEqual("origin.test", origins.Requests.Single().Host);
        CollectionAssert.Contains(log.Notes.ToList(), "HTTPS proxy: curl's connection to the proxy is TLS (Tls12, ALPN h2); requests are read as HTTP/2 streams.");
        CollectionAssert.Contains(log.Notes.ToList(), "Stream 1: tunnelling to origin.test:8080; answered 200.");
    }

    [TestMethod]
    public async Task ServeAsync_CurlsForwardedGetStream_ForwardsItOverHttp11AndRelaysTheResponse()
    {
        var request = Fixture("https-proxy-h2-forward", "request.bin");
        var origin = Connection(OriginResponse);
        var origins = new InMemoryOriginConnector().ScriptConnection("origin.test", 80, origin);
        var client = Secured(request[..ForwardFirstBurstEnd]);
        var log = new RecordingExchangeLog();

        await new HttpProxyProtocolServer(origins).ServeAsync(client, Context(log));

        var response = Http2TestClient.Responses(client.WrittenBytes)[1];
        Assert.AreEqual("GET /a?b HTTP/1.1\r\nHost: origin.test\r\nuser-agent: curl/8.21.0\r\naccept: */*\r\nVia: 1.1 surl\r\n\r\n", Latin1(origin.WrittenBytes));
        Assert.AreEqual("200", response.Status);
        CollectionAssert.AreEqual(
            new[] { ":status 200", "content-length 2", "via 1.1 surl" },
            response.Fields.Select(field => $"{field.Name} {field.Value}").ToArray());
        Assert.AreEqual("ok", response.BodyText);
        Assert.IsTrue(response.EndedOnData);
        CollectionAssert.Contains(log.Notes.ToList(), "Stream 1: forwarded GET to origin.test:80; the origin answered 200.");
    }

    [TestMethod]
    public async Task ServeAsync_H2AgreedButNotThePreface_ClosesWithoutWritingOrConnecting()
    {
        var origins = new InMemoryOriginConnector();
        var client = Secured("GET http://origin.test/ HTTP/1.1\r\n\r\n"u8.ToArray());
        var log = new RecordingExchangeLog();

        await new HttpProxyProtocolServer(origins).ServeAsync(client, Context(log));

        Assert.IsEmpty(client.WrittenBytes);
        Assert.IsEmpty(origins.Requests);
        Assert.AreEqual("The 36 bytes read are not the HTTP/2 connection preface ALPN h2 promised; the connection closes.", log.Notes.Last());
    }

    [TestMethod]
    public async Task ServeAsync_H2AgreedAndThePrefaceNeverCompletes_ClosesAtTheHeadTimeout()
    {
        var clock = new ManualTimeProvider(Now);
        var client = IncompletePreface();
        var log = new RecordingExchangeLog();

        var serving = new HttpProxyProtocolServer(new InMemoryOriginConnector()).ServeAsync(client, Context(log, clock: clock));
        await Http2TestClient.WaitUntilAsync(() => clock.ActiveTimerCount > 0);
        clock.Advance(ExchangeLimits.Default.HeadTimeout);
        await serving;

        Assert.IsEmpty(client.WrittenBytes);
        Assert.AreEqual("The HTTP/2 connection preface was not complete within the head timeout (6 bytes read); the connection closes.", log.Notes.Last());
    }

    [TestMethod]
    public async Task ServeAsync_FirstHeadClockStartedBeforeServing_ClosesTheIncompletePrefaceWhenTheTimeLeftRunsOut()
    {
        var clock = new ManualTimeProvider(Now);
        var client = IncompletePreface();
        var log = new RecordingExchangeLog();
        var start = clock.GetTimestamp();
        var elapsed = TimeSpan.FromSeconds(10);
        clock.Advance(elapsed);
        var context = Context(log, clock: clock) with { FirstHeadClockStartTimestamp = start };

        var serving = new HttpProxyProtocolServer(new InMemoryOriginConnector()).ServeAsync(client, context);
        await Http2TestClient.WaitUntilAsync(() => clock.ActiveTimerCount > 0);
        clock.Advance(ExchangeLimits.Default.HeadTimeout - elapsed - TimeSpan.FromTicks(1));

        Assert.IsFalse(serving.IsCompleted);
        Assert.AreEqual(1, clock.ActiveTimerCount);

        clock.Advance(TimeSpan.FromTicks(1));
        await serving;

        Assert.IsEmpty(client.WrittenBytes);
        Assert.AreEqual("The HTTP/2 connection preface was not complete within the head timeout (6 bytes read); the connection closes.", log.Notes.Last());
    }

    [TestMethod]
    public async Task ServeAsync_FirstHeadTimeAlreadyUsedUp_ClosesWithoutReadingThePreface()
    {
        var clock = new ManualTimeProvider(Now);
        var client = IncompletePreface();
        var log = new RecordingExchangeLog();
        var start = clock.GetTimestamp();
        clock.Advance(ExchangeLimits.Default.HeadTimeout + TimeSpan.FromSeconds(1));
        var context = Context(log, clock: clock) with { FirstHeadClockStartTimestamp = start };

        await new HttpProxyProtocolServer(new InMemoryOriginConnector()).ServeAsync(client, context);

        Assert.IsEmpty(client.WrittenBytes);
        Assert.AreEqual("The HTTP/2 connection preface was not complete within the head timeout (0 bytes read); the connection closes.", log.Notes.Last());
    }

    // An infinite head timeout, and one longer than a timer can wait, both with a start set.
    [TestMethod]
    [DataRow(-1)]
    [DataRow(60 * 24 * 60 * 60 * 1000L)]
    public async Task ServeAsync_NoLimitOnTheHeadAndAFirstHeadClockStart_NeverTimesThePrefaceOut(long headTimeoutMilliseconds)
    {
        var clock = new ManualTimeProvider(Now);
        var client = new InteractiveClientConnection(H2Session);
        var log = new RecordingExchangeLog();
        var limits = ExchangeLimits.Default with { HeadTimeout = TimeSpan.FromMilliseconds(headTimeoutMilliseconds) };
        var start = clock.GetTimestamp();
        clock.Advance(TimeSpan.FromDays(1));
        var context = Context(log, limits, clock) with { FirstHeadClockStartTimestamp = start };

        var serving = new HttpProxyProtocolServer(new InMemoryOriginConnector()).ServeAsync(client, context);
        client.Send("PRI * "u8.ToArray());
        await Http2TestClient.WaitUntilAsync(() => clock.ActiveTimerCount > 0);
        clock.Advance(TimeSpan.FromDays(365));

        Assert.IsFalse(serving.IsCompleted);

        client.HalfClose();
        await serving;

        Assert.AreEqual("The 6 bytes read are not the HTTP/2 connection preface ALPN h2 promised; the connection closes.", log.Notes.Last());
    }

    [TestMethod]
    public async Task ServeAsync_ClientFailsWhileAForwardedStreamWaitsForTheOriginsHead_EndsTheExchangeAndClosesTheOrigin()
    {
        var origin = HeldOpenConnection();
        var (client, serving) = ServeCurlsForwardedGet(new InMemoryOriginConnector().ScriptConnection("origin.test", 80, origin));
        await Http2TestClient.WaitUntilAsync(() => origin.WrittenBytes.Length > 0);

        client.Fail();

        await serving.WaitAsync(TimeSpan.FromSeconds(10), TestContext.CancellationToken);
        Assert.IsTrue(origin.Disposed);
    }

    [TestMethod]
    public async Task ServeAsync_ClientResetsAForwardedStreamWaitingForTheOriginsHead_ClosesTheOriginAndAnswersNothing()
    {
        var origin = HeldOpenConnection();
        var (client, serving) = ServeCurlsForwardedGet(new InMemoryOriginConnector().ScriptConnection("origin.test", 80, origin));
        await Http2TestClient.WaitUntilAsync(() => origin.WrittenBytes.Length > 0);

        client.Send(Http2TestClient.Frame(new Http2RstStreamFrame(1, Http2ErrorCode.Cancel)));
        await Http2TestClient.WaitUntilAsync(() => origin.Disposed);
        client.HalfClose();
        await serving.WaitAsync(TimeSpan.FromSeconds(10), TestContext.CancellationToken);

        Assert.IsNull(Response(client));
    }

    [TestMethod]
    public async Task ServeAsync_ClientResetsAStreamWaitingToConnectToTheOrigin_GivesTheConnectUp()
    {
        var origins = new NeverConnectingOriginConnector();
        var (client, serving) = ServeCurlsForwardedGet(origins);
        await origins.Connecting.Task.WaitAsync(TimeSpan.FromSeconds(10), TestContext.CancellationToken);

        client.Send(Http2TestClient.Frame(new Http2RstStreamFrame(1, Http2ErrorCode.Cancel)));
        await origins.GivenUp.Task.WaitAsync(TimeSpan.FromSeconds(10), TestContext.CancellationToken);
        client.HalfClose();
        await serving.WaitAsync(TimeSpan.FromSeconds(10), TestContext.CancellationToken);

        Assert.IsNull(Response(client));
    }

    // The hold is on a clock nobody advances, so only the reset can end it.
    [TestMethod]
    public async Task ServeAsync_ClientResetsAForwardedStreamHeldByAFaultDelay_EndsTheHoldAndContactsNoOrigin()
    {
        var origins = new InMemoryOriginConnector();
        var idleClock = new RecordingIdleClock();
        var client = new InteractiveClientConnection(H2Session);
        var context = Context(new RecordingExchangeLog(), cancellationToken: TestContext.CancellationToken) with
        {
            Faults = new ScriptedFaultPlan(new FaultRule("f1", FaultKind.Delay) { Stage = FaultStage.Command, Scheme = "http-proxy", DelayMilliseconds = 500 }),
            TimeProvider = new ManualTimeProvider(Now),
            IdleClock = idleClock,
        };
        var serving = new HttpProxyProtocolServer(origins).ServeAsync(client, context);
        client.Send(Fixture("https-proxy-h2-forward", "request.bin")[..ForwardFirstBurstEnd]);
        await idleClock.FirstPause.WaitAsync(TimeSpan.FromSeconds(10), TestContext.CancellationToken);

        client.Send(Http2TestClient.Frame(new Http2RstStreamFrame(1, Http2ErrorCode.Cancel)));
        client.HalfClose();
        await serving.WaitAsync(TimeSpan.FromSeconds(10), TestContext.CancellationToken);

        Assert.IsFalse(idleClock.IsPaused);
        Assert.IsNull(Response(client));
        Assert.IsEmpty(origins.Requests);
    }

    private (InteractiveClientConnection Client, Task Serving) ServeCurlsForwardedGet(IOriginConnector origins)
    {
        var client = new InteractiveClientConnection(H2Session);
        var serving = new HttpProxyProtocolServer(origins).ServeAsync(client, Context(new RecordingExchangeLog(), cancellationToken: TestContext.CancellationToken));
        client.Send(Fixture("https-proxy-h2-forward", "request.bin")[..ForwardFirstBurstEnd]);

        return (client, serving);
    }

    private static InMemoryConnection IncompletePreface() =>
        new([(ReadOnlyMemory<byte>)"PRI * "u8.ToArray()], peerHalfClosesWhenExhausted: false, initialTlsSession: H2Session);

    private static Http2TestResponse? Response(InteractiveClientConnection client) =>
        Http2TestClient.Responses(client.WrittenBytes).GetValueOrDefault(1);

    private static InMemoryConnection Secured(byte[] bytes) =>
        new([bytes], new IPEndPoint(IPAddress.Loopback, 3129), initialTlsSession: H2Session);

    // An origin that never answers the connection attempt, and says when the proxy gives it up.
    private sealed class NeverConnectingOriginConnector : IOriginConnector
    {
        public TaskCompletionSource Connecting { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public TaskCompletionSource GivenUp { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public async ValueTask<IConnection> ConnectAsync(string host, int port, TimeSpan timeout, CancellationToken cancellationToken)
        {
            Connecting.TrySetResult();
            try
            {
                await Task.Delay(Timeout.InfiniteTimeSpan, cancellationToken);
            }
            finally
            {
                GivenUp.TrySetResult();
            }

            throw new InvalidOperationException("An infinite delay ends only by being cancelled.");
        }
    }
}
