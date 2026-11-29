using System.Net.Security;
using System.Security.Authentication;
using Surl.Hpack;
using Surl.Http2;
using Surl.Protocol.Abstractions;
using static Surl.Protocol.HttpProxy.ProxyTestKit;

namespace Surl.Protocol.HttpProxy;

/// <summary>
/// The one-second write deadline of the answers the proxy makes at a limit - <c>408</c>,
/// <c>413</c>, <c>431</c> and <c>504</c> (ADR-0006 section 5 and amendment 3; ADR-0088
/// decision 7) - against a client that stopped reading, over HTTP/1.1 and over HTTP/2.
/// </summary>
[TestClass]
public sealed class LimitAnswerWriteDeadlineTests
{
    private const string Get = "GET http://origin.test/a HTTP/1.1\r\nHost: origin.test\r\n\r\n";

    private const string Connect = "CONNECT origin.test:443 HTTP/1.1\r\nHost: origin.test:443\r\n\r\n";

    private const string ChunkedPost = "POST http://origin.test/ HTTP/1.1\r\nHost: origin.test\r\nTransfer-Encoding: chunked\r\n\r\n";

    private static readonly TimeSpan AlmostOneSecond = TimeSpan.FromMilliseconds(999);

    private static readonly TlsSession H2Session =
        new(SslProtocols.Tls12, TlsCipherSuite.TLS_ECDHE_RSA_WITH_AES_256_GCM_SHA384, "h2", null, null);

    private readonly ManualTimeProvider clock = new(Now);

    private readonly RecordingExchangeLog log = new();

    public TestContext TestContext { get; set; } = null!;

    [TestMethod]
    public async Task ServeAsync_RequestHeadTooLargeAndTheClientStalled_GivesUpThe431AfterOneSecondWithoutAbort()
    {
        var client = Stalled("GET http://origin.test/a HTTP/1.1\r\nX-Big: " + new string('a', 200) + "\r\n\r\n");

        var serving = ServeAsync(client, new InMemoryOriginConnector(), ExchangeLimits.Default with { MaxRequestHeadBytes = 100 });

        await AssertEndsOneSecondAfterTheStallAsync(serving, client, Missed(431));
    }

    [TestMethod]
    public async Task ServeAsync_RequestHeadTimedOutAndTheClientStalled_GivesUpThe408AfterOneSecondWithoutAbort()
    {
        var client = Stalled("GET http://origin.test/a HTTP/1.1\r\n");

        var serving = ServeAsync(client, new InMemoryOriginConnector());
        await Http2TestClient.WaitUntilAsync(() => clock.ActiveTimerCount > 0);
        clock.Advance(ExchangeLimits.Default.HeadTimeout);

        await AssertEndsOneSecondAfterTheStallAsync(serving, client, Missed(408));
    }

    [TestMethod]
    public async Task ServeAsync_ContentLengthOverTheUploadLimitAndTheClientStalled_GivesUpThe413AfterOneSecondWithoutAbort()
    {
        var client = Stalled("POST http://origin.test/ HTTP/1.1\r\nHost: origin.test\r\nContent-Length: 11\r\n\r\n");

        var serving = ServeAsync(client, new InMemoryOriginConnector(), ExchangeLimits.Default with { MaxUploadBytes = 10 });

        await AssertEndsOneSecondAfterTheStallAsync(serving, client, Missed(413));
    }

    [TestMethod]
    public async Task ServeAsync_ChunkedBodyOverTheUploadLimitAndTheClientStalled_GivesUpThe413AfterOneSecondWithoutAbort()
    {
        var origin = Connection();
        var origins = new InMemoryOriginConnector().ScriptConnection("origin.test", 80, origin);
        var client = Stalled(ChunkedPost + "b\r\nhello world\r\n0\r\n\r\n");

        var serving = ServeAsync(client, origins, ExchangeLimits.Default with { MaxUploadBytes = 10 });

        await AssertEndsOneSecondAfterTheStallAsync(serving, client, Missed(413));
        Assert.IsTrue(origin.Disposed);
    }

    [TestMethod]
    [DataRow(Get, 80)]
    [DataRow(Connect, 443)]
    [DataRow("GET ftp://origin.test/a HTTP/1.1\r\nHost: origin.test\r\n\r\n", 21)]
    public async Task ServeAsync_OriginThatDidNotAcceptInTimeAndTheClientStalled_GivesUpThe504AfterOneSecondWithoutAbort(string request, int port)
    {
        var origins = new InMemoryOriginConnector().ScriptFailure("origin.test", port, OriginConnectionFailure.TimedOut);
        var client = Stalled(request);

        var serving = ServeAsync(client, origins);

        await AssertEndsOneSecondAfterTheStallAsync(serving, client, Missed(504));
    }

    [TestMethod]
    [DataRow(Get, 80)]
    [DataRow("GET ftp://origin.test/a HTTP/1.1\r\nHost: origin.test\r\n\r\n", 21)]
    public async Task ServeAsync_SilentOriginAndTheClientStalled_GivesUpThe504AfterOneSecondWithoutAbort(string request, int port)
    {
        var origins = new InMemoryOriginConnector().ScriptConnection("origin.test", port, HeldOpenConnection());
        var client = Stalled(request);

        var serving = ServeAsync(client, origins);
        await Http2TestClient.WaitUntilAsync(() => clock.ActiveTimerCount > 0);
        clock.Advance(ExchangeLimits.Default.HeadTimeout);

        await AssertEndsOneSecondAfterTheStallAsync(serving, client, Missed(504));
    }

    [TestMethod]
    public async Task ServeAsync_CompletionOfWritesThatTakesNoToken_IsGivenUpAfterOneSecond()
    {
        var client = new StalledWriteConnection([Bytes(Connect.Replace("\r\n\r\n", "\r\nConnection: close\r\n\r\n"))], writesThatComplete: 2, ignoresCancellation: true);
        var origins = new InMemoryOriginConnector().ScriptFailure("origin.test", 443, OriginConnectionFailure.TimedOut);

        var serving = ServeAsync(client, origins);

        await AssertEndsOneSecondAfterTheStallAsync(serving, client, Missed(504));
        Assert.AreEqual(Answer(504, "Gateway Timeout", closes: true), Latin1(client.WrittenBytes));
    }

    [TestMethod]
    public async Task ServeAsync_ExchangeCancelledWhileALimitAnswerIsWritten_ThrowsAndNotesNoMissedDeadline()
    {
        var client = Stalled(Get);
        var origins = new InMemoryOriginConnector().ScriptFailure("origin.test", 80, OriginConnectionFailure.TimedOut);
        using var exchange = CancellationTokenSource.CreateLinkedTokenSource(TestContext.CancellationToken);
        var serving = new HttpProxyProtocolServer(origins).ServeAsync(client, Context(log, clock: clock, cancellationToken: exchange.Token));
        await client.Stalled;

        await exchange.CancelAsync();

        await Assert.ThrowsAsync<OperationCanceledException>(() => serving);
        CollectionAssert.DoesNotContain(log.Notes.ToList(), Missed(504));
    }

    [TestMethod]
    [DataRow("400", "GET /a HTTP/1.1\r\nHost: origin.test\r\n\r\n", null)]
    [DataRow("504", Get, "504")]
    public async Task ServeAsync_AnswerThatIsNoLimits_HasNoWriteDeadline(string status, string request, string? faultReply)
    {
        var client = Stalled(request);
        using var exchange = CancellationTokenSource.CreateLinkedTokenSource(TestContext.CancellationToken);
        var context = Context(log, clock: clock, cancellationToken: exchange.Token) with
        {
            Faults = faultReply is null ? EmptyFaultPlan.Instance : new ScriptedFaultPlan(new FaultRule("f1", FaultKind.Error) { Reply = faultReply }),
        };

        var serving = new HttpProxyProtocolServer(new InMemoryOriginConnector()).ServeAsync(client, context);
        await client.Stalled;

        Assert.AreEqual(0, clock.ActiveTimerCount, $"The {status} runs under no deadline.");
        await exchange.CancelAsync();
        await Assert.ThrowsAsync<OperationCanceledException>(() => serving);
    }

    // The server's first two writes are its SETTINGS and the acknowledgement of the client's;
    // the third is the answer's HEADERS and the fourth its DATA.
    [TestMethod]
    [DataRow(2)]
    [DataRow(3)]
    public async Task ServeAsync_Http2UploadOverTheLimitAndTheClientStalled_GivesUpThe413AfterOneSecondWritingNothingMore(int writesThatComplete)
    {
        var curl = new Http2TestClient();
        var post = curl.Headers(1, Http2TestClient.RequestFields("POST", "/a", ("content-length", "11")), endStream: false);
        var client = Http2Stalled(writesThatComplete, Http2TestClient.Start(), post);

        var serving = ServeAsync(client, new InMemoryOriginConnector(), ExchangeLimits.Default with { MaxUploadBytes = 10 });

        await AssertEndsOneSecondAfterTheStallAsync(serving, client, MissedOnStream(1, 413));
        Assert.AreEqual(writesThatComplete + 1, client.WriteCalls, "No GOAWAY follows an answer given up.");
    }

    [TestMethod]
    public async Task ServeAsync_Http2OriginThatDidNotAcceptInTimeAndTheClientStalled_GivesUpThe504AfterOneSecond()
    {
        var origins = new InMemoryOriginConnector().ScriptFailure("origin.test", 443, OriginConnectionFailure.TimedOut);
        var client = Http2Stalled(2, Http2TestClient.Start(), new Http2TestClient().Headers(1, Http2ConnectFields, endStream: false));

        var serving = ServeAsync(client, origins);

        await AssertEndsOneSecondAfterTheStallAsync(serving, client, MissedOnStream(1, 504));
    }

    [TestMethod]
    public async Task ServeAsync_Http2LimitAnswerGivenUpBesideATunnel_EndsTheTunnelToo()
    {
        var origin = HeldOpenConnection();
        var origins = new InMemoryOriginConnector().ScriptConnection("origin.test", 443, origin);
        var curl = new Http2TestClient();
        var connect = curl.Headers(1, Http2ConnectFields, endStream: false);
        var post = curl.Headers(3, Http2TestClient.RequestFields("POST", "/a", ("content-length", "11")), endStream: false);
        var client = Http2Stalled(3, Http2TestClient.Start(), connect, post);

        var serving = ServeAsync(client, origins, ExchangeLimits.Default with { MaxUploadBytes = 10 });

        await AssertEndsOneSecondAfterTheStallAsync(serving, client, MissedOnStream(3, 413));
        Assert.IsTrue(origin.Disposed);
    }

    [TestMethod]
    public async Task ServeAsync_Http2ClientThatGrantsNoWindowForALimitAnswer_ClosesAfterOneSecondWithoutGoAway()
    {
        var curl = new Http2TestClient();
        var post = curl.Headers(1, Http2TestClient.RequestFields("POST", "/a", ("content-length", "11")), endStream: false);
        var start = Http2TestClient.Start(new Http2Setting(Http2SettingIdentifier.InitialWindowSize, 0));
        var client = new InMemoryConnection([(ReadOnlyMemory<byte>)Http2TestClient.Concat(start, post)], peerHalfClosesWhenExhausted: false, initialTlsSession: H2Session);

        var serving = new HttpProxyProtocolServer(new InMemoryOriginConnector())
            .ServeAsync(client, Context(log, ExchangeLimits.Default with { MaxUploadBytes = 10 }, clock, TestContext.CancellationToken));
        await Http2TestClient.WaitUntilAsync(() => clock.ActiveTimerCount == 1 && Http2TestClient.Responses(client.WrittenBytes).ContainsKey(1));
        clock.Advance(AlmostOneSecond);
        Assert.IsFalse(serving.IsCompleted);
        clock.Advance(TimeSpan.FromMilliseconds(1));
        await serving;

        Assert.IsFalse(client.Aborted);
        Assert.IsNull(Http2TestClient.GoAway(client.WrittenBytes));
        CollectionAssert.Contains(log.Notes.ToList(), MissedOnStream(1, 413));
    }

    [TestMethod]
    public async Task ServeAsync_Http2ConnectionCancelledAtShutdownWithNoAnswerGivenUp_Throws()
    {
        var client = new InMemoryConnection([(ReadOnlyMemory<byte>)Http2TestClient.Start()], peerHalfClosesWhenExhausted: false, initialTlsSession: H2Session);
        using var shutdown = CancellationTokenSource.CreateLinkedTokenSource(TestContext.CancellationToken);
        var context = Context(log, clock: clock, cancellationToken: shutdown.Token) with { ShutdownToken = shutdown.Token };
        var serving = new HttpProxyProtocolServer(new InMemoryOriginConnector()).ServeAsync(client, context);

        await shutdown.CancelAsync();

        await Assert.ThrowsAsync<OperationCanceledException>(() => serving);
        Assert.IsFalse(client.Aborted);
    }

    private static IReadOnlyList<HpackHeaderField> Http2ConnectFields => [new(":method", "CONNECT"), new(":authority", "origin.test:443")];

    private static StalledWriteConnection Stalled(string request) => new([Bytes(request)]);

    private static StalledWriteConnection Http2Stalled(int writesThatComplete, params byte[][] sent) =>
        new([(ReadOnlyMemory<byte>)Http2TestClient.Concat(sent)], writesThatComplete, tlsSession: H2Session);

    private static string Missed(int code) =>
        $"The {code} was not written within its 1-second write deadline; the connection is closed without it.";

    private static string MissedOnStream(int streamId, int code) =>
        $"Stream {streamId}: the {code} was not written within its 1-second write deadline; the connection is closed without it.";

    private Task ServeAsync(IConnection client, InMemoryOriginConnector origins, ExchangeLimits? limits = null) =>
        new HttpProxyProtocolServer(origins).ServeAsync(client, Context(log, limits, clock, TestContext.CancellationToken));

    private async Task AssertEndsOneSecondAfterTheStallAsync(Task serving, StalledWriteConnection client, string note)
    {
        await client.Stalled;
        clock.Advance(AlmostOneSecond);
        Assert.IsFalse(serving.IsCompleted, "The deadline has not passed.");

        clock.Advance(TimeSpan.FromMilliseconds(1));
        await serving.WaitAsync(TimeSpan.FromSeconds(10), TestContext.CancellationToken);

        Assert.IsFalse(client.Aborted);
        CollectionAssert.Contains(log.Notes.ToList(), note);
    }
}
