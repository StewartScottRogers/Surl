using System.Net;
using Surl.Cryptography.Hpke;
using Surl.Protocol.Abstractions;
using Surl.Quic;
using Surl.Tls13;
using static Surl.Extended.Protocol.DnsQuery.DnsTestQueries;

namespace Surl.Extended.Protocol.DnsQuery;

/// <summary>
/// The DNS server over QUIC through the datagram seam (ADR-0092 decision 5), over the in-memory
/// QUIC test connection (<see cref="DnsOverQuicTestClient"/>), whose ClientHello offers ALPN
/// <c>doq</c> and <c>h3-29</c>.
/// </summary>
[TestClass]
public sealed class DnsOverQuicProtocolServerTests
{
    private const ushort TypeA = 1;

    public TestContext TestContext { get; set; } = null!;

    private CancellationToken Token => TestContext.CancellationToken;

    [TestMethod]
    public async Task ServeAsync_ClientSilentPastTheHeadTimeoutBeforeTheHandshakeEnds_ThrowsSayingSo()
    {
        using var client = new DnsOverQuicTestClient();
        var time = new ManualTimeProvider();
        var context = Context() with { TimeProvider = time };
        var serving = Server(client).ServeAsync(client.Flow, context);
        await client.UntilAsync(
            () =>
            {
                time.Advance(TimeSpan.FromSeconds(10));
                return serving.IsCompleted;
            },
            Token);

        var failure = await Assert.ThrowsExactlyAsync<TlsHandshakeException>(() => serving);
        Assert.AreEqual($"no handshake within the head timeout of {context.Limits.HeadTimeout.TotalSeconds} s", failure.OperatorReason);
    }

    [TestMethod]
    public async Task ServeAsync_ClientBreakingAQuicRuleAfterTheHandshake_NotesThatSurlClosedForItAndWhy()
    {
        using var client = new DnsOverQuicTestClient();
        var log = new RecordingExchangeLog();
        client.Watch(Server(client).ServeAsync(client.Flow, DnsOverQuicConnectionServerTests.Context(log, Token)));
        await client.CompleteHandshakeAsync(Token);
        client.SendQuery(0, Query("web.example.test", TypeA, id: 0));
        await client.UntilAsync(() => client.HasEnded(0), Token);

        client.Flow.DeliverFromClient(client.Quic.SealOneRtt(new QuicHandshakeDoneFrame()));
        await client.UntilAsync(() => log.Notes.ToArray().Any(note => note.StartsWith("surl closed", StringComparison.Ordinal)), Token);

        CollectionAssert.Contains(log.Notes.ToArray(), "surl closed the QUIC connection with transport error 0xa (ProtocolViolation): A client sends no NEW_TOKEN or HANDSHAKE_DONE, and the server's only connection ID is in use (RFC 9000 sections 19.7, 19.16 and 19.20).");
    }

    [TestMethod]
    public void Constructor_NullArguments_Throw()
    {
        using var key = System.Security.Cryptography.RSA.Create(2048);

        Assert.ThrowsExactly<ArgumentNullException>(() => new DnsOverQuicProtocolServer(null!, [], key, TimeSpan.Zero));
        Assert.ThrowsExactly<ArgumentNullException>(() => new DnsOverQuicProtocolServer(new DnsZoneSet(), null!, key, TimeSpan.Zero));
        Assert.ThrowsExactly<ArgumentNullException>(() => new DnsOverQuicProtocolServer(new DnsZoneSet(), [], null!, TimeSpan.Zero));
    }

    [TestMethod]
    public void Schemes_IsDns()
    {
        using var key = System.Security.Cryptography.RSA.Create(2048);

        CollectionAssert.AreEqual(new[] { "dns" }, new DnsOverQuicProtocolServer(new DnsZoneSet(), [], key, TimeSpan.Zero).Schemes.ToArray());
    }

    [TestMethod]
    public async Task ServeAsync_NullArguments_Throw()
    {
        using var client = new DnsOverQuicTestClient();
        var server = Server(client);

        await Assert.ThrowsExactlyAsync<ArgumentNullException>(() => server.ServeAsync(null!, Context()));
        await Assert.ThrowsExactlyAsync<ArgumentNullException>(() => server.ServeAsync(client.Flow, null!));
    }

    [TestMethod]
    public void Options_AreAdr0092sTransportParametersWithDoqOnly()
    {
        using var client = new DnsOverQuicTestClient();

        var options = Server(client, TimeSpan.FromSeconds(120)).Options(Context() with { Limits = ExchangeLimits.Default with { HeadTimeout = TimeSpan.FromSeconds(30) } });

        CollectionAssert.AreEqual(new[] { "doq" }, options.ApplicationProtocols.ToArray());
        Assert.AreEqual(100UL, options.InitialMaxStreamsBidi);
        Assert.AreEqual(0UL, options.InitialMaxStreamsUni);
        Assert.IsNull(options.MaxDatagramFrameSize);
        Assert.AreEqual(TimeSpan.FromSeconds(120), options.IdleTimeout);
        Assert.AreEqual(TimeSpan.FromSeconds(30), options.HandshakeTimeout);
    }

    [TestMethod]
    public void Options_EchKeys_AreTheServers()
    {
        using var client = new DnsOverQuicTestClient();
        var privateKey = new byte[HpkeBaseMode.KeySize];
        privateKey[0] = 8;
        var key = new EchServerKey(
            EchConfig.Create(new EchConfigContents(7, 0x0020, HpkeBaseMode.ComputePublicKey(privateKey), [new EchCipherSuite(1, 1)], 64, "public.test", [])),
            privateKey);
        var server = new DnsOverQuicProtocolServer(DnsTestZones.LoadExample(), [client.SelfSignedCertificate()], client.Key, TimeSpan.Zero) { EchKeys = [key] };

        CollectionAssert.AreEqual(new[] { key }, server.Options(Context()).EchKeys.ToArray());
        Assert.IsEmpty(Server(client).Options(Context()).EchKeys);
    }

    [TestMethod]
    [DataRow(-1.0, DisplayName = "infinite")]
    [DataRow(60.0 * 24 * 60 * 60, DisplayName = "longer than a timer can wait")]
    public void Options_HeadTimeoutNoTimerCanWaitFor_IsNoHandshakeTimeout(double seconds)
    {
        using var client = new DnsOverQuicTestClient();
        var headTimeout = seconds < 0 ? Timeout.InfiniteTimeSpan : TimeSpan.FromSeconds(seconds);

        var options = Server(client).Options(Context() with { Limits = ExchangeLimits.Default with { HeadTimeout = headTimeout } });

        Assert.IsNull(options.HandshakeTimeout);
    }

    [TestMethod]
    [DataRow(ConnectionRefusal.TooManyConnections)]
    [DataRow(ConnectionRefusal.TooManyConnectionsFromAddress)]
    public async Task WriteRefusalAsync_FirstInitial_SendsOneInitialHoldingConnectionCloseConnectionRefused(ConnectionRefusal refusal)
    {
        using var client = new DnsOverQuicTestClient();
        var server = Server(client);

        await server.WriteRefusalAsync(client.Flow, refusal, Token);

        client.Quic.Receive(client.Flow.SentDatagrams);
        Assert.AreEqual(0x02UL, client.TransportCloseCode);
        Assert.IsNull(client.CloseCode);
    }

    [TestMethod]
    public async Task WriteRefusalAsync_FirstDatagramNotAVersion1Initial_SendsNoBytes()
    {
        using var client = new DnsOverQuicTestClient();
        var server = Server(client);
        await using var flow = new InMemoryDatagramFlow(new byte[1200]);

        await server.WriteRefusalAsync(flow, ConnectionRefusal.TooManyConnections, Token);

        Assert.IsEmpty(flow.SentDatagrams);
    }

    [TestMethod]
    public async Task WriteRefusalAsync_NullFlow_Throws()
    {
        using var client = new DnsOverQuicTestClient();
        var server = Server(client);

        await Assert.ThrowsExactlyAsync<ArgumentNullException>(() => server.WriteRefusalAsync(null!, ConnectionRefusal.TooManyConnections, Token).AsTask());
    }

    [TestMethod]
    public async Task ServeAsync_QueryOverDoq_IsAnsweredOnItsStream()
    {
        using var client = new DnsOverQuicTestClient();
        client.Watch(Server(client).ServeAsync(client.Flow, Context()));
        await client.CompleteHandshakeAsync(Token);

        client.SendQuery(0, Query("web.example.test", TypeA, id: 0));
        await client.UntilAsync(() => client.HasEnded(0), Token);

        Assert.AreEqual(IPAddress.Parse("192.0.2.80"), ((DnsAddressData)client.Answers(0).Single().Answers.Single().Data).Address);
    }

    [TestMethod]
    public async Task ServeAsync_QueryOverDoq_ReportsTheQuestionToTheDecryptedBytesSink()
    {
        var sink = new UnitTestRecordingDecryptedBytesSink();
        using var client = new DnsOverQuicTestClient();
        client.Watch(Server(client).ServeAsync(client.Flow, Context() with { DecryptedBytes = sink }));
        await client.CompleteHandshakeAsync(Token);

        client.SendQuery(0, Query("web.example.test", TypeA, id: 0));
        await client.UntilAsync(() => client.HasEnded(0), Token);

        Assert.IsTrue(sink.HasReceived("example"));
    }

    [TestMethod]
    public async Task ServeAsync_ExchangeCancelledOnceServing_ClosesTheConnectionWithNoError()
    {
        using var client = new DnsOverQuicTestClient();
        using var exchange = new CancellationTokenSource();
        client.Watch(Server(client).ServeAsync(client.Flow, Context(exchange.Token)));
        await client.CompleteHandshakeAsync(Token);
        client.SendQuery(0, Query("web.example.test", TypeA, id: 0));
        await client.UntilAsync(() => client.HasEnded(0), Token);

        await exchange.CancelAsync();
        await client.FinishAsync(Token);

        Assert.AreEqual((ulong)DnsOverQuicErrorCode.NoError, client.CloseCode);
    }

    [TestMethod]
    public async Task ServeAsync_ShutdownTokenCancelledWithTheExchange_EndsOnAClockThatDoesNotMove()
    {
        using var client = new DnsOverQuicTestClient();
        using var exchange = new CancellationTokenSource();
        using var shutdown = new CancellationTokenSource();
        var serving = Server(client).ServeAsync(client.Flow, ShutdownContext(new ManualTimeProvider(), exchange.Token, shutdown.Token));
        client.Watch(serving);
        await client.CompleteHandshakeAsync(Token);
        client.SendQuery(0, Query("web.example.test", TypeA, id: 0));
        await client.UntilAsync(() => client.HasEnded(0), Token);

        await shutdown.CancelAsync();
        await exchange.CancelAsync();
        await client.FinishAsync(Token);

        Assert.AreEqual((ulong)DnsOverQuicErrorCode.NoError, client.CloseCode);
    }

    [TestMethod]
    public async Task ServeAsync_ExchangeCancelledForALimit_HoldsTheClosingStateUntilShutdown()
    {
        using var client = new DnsOverQuicTestClient();
        using var exchange = new CancellationTokenSource();
        using var shutdown = new CancellationTokenSource();
        var serving = Server(client).ServeAsync(client.Flow, ShutdownContext(new ManualTimeProvider(), exchange.Token, shutdown.Token));
        client.Watch(serving);
        await client.CompleteHandshakeAsync(Token);
        client.SendQuery(0, Query("web.example.test", TypeA, id: 0));
        await client.UntilAsync(() => client.HasEnded(0), Token);

        await exchange.CancelAsync();
        await client.UntilAsync(() => client.CloseCode is not null, Token);
        var completedInTheClosingState = serving.IsCompleted;
        await shutdown.CancelAsync();
        await client.FinishAsync(Token);

        Assert.IsFalse(completedInTheClosingState);
    }

    [TestMethod]
    public async Task ServeAsync_ExchangeCancelledBeforeTheHandshakeCompletes_StopsAtOnce()
    {
        using var client = new DnsOverQuicTestClient();
        using var exchange = new CancellationTokenSource();
        var serving = Server(client).ServeAsync(client.Flow, Context(exchange.Token));
        await client.UntilAsync(() => client.Quic.ClientFinished is not null, Token);

        await exchange.CancelAsync();

        await Assert.ThrowsAsync<OperationCanceledException>(() => serving.WaitAsync(TimeSpan.FromSeconds(30), Token));
    }

    [TestMethod]
    public async Task ServeAsync_FlowCutByAGracefulDropFault_ClosesTheConnectionWithNoErrorInPlaceOfTheAnswer()
    {
        using var client = new DnsOverQuicTestClient();
        var cut = new UnitTestGracefullyCutDatagramFlow(client.Flow, long.MaxValue);
        client.Watch(Server(client).ServeAsync(cut, Context()));
        await client.CompleteHandshakeAsync(Token);
        client.SendQuery(0, Query("web.example.test", TypeA, id: 0));
        await client.UntilAsync(() => client.HasEnded(0), Token);

        cut.BytesLeft = 0;
        client.SendQuery(4, Query("web.example.test", TypeA, id: 0));
        await client.UntilAsync(() => client.OneRttFrames<QuicConnectionCloseFrame>().Any(), Token);

        var closes = client.OneRttFrames<QuicConnectionCloseFrame>().Select(frame => (frame.IsApplicationError, frame.ErrorCode)).Distinct();
        Assert.AreEqual((false, (ulong)QuicTransportErrorCode.NoError), closes.Single());
        Assert.IsEmpty(client.StreamSent(4).Data);
        Assert.IsTrue(cut.IsCut);
        Assert.IsNotEmpty(cut.ClosingDatagrams);
    }

    [TestMethod]
    public void Server_HasAGracefulCloseOfItsOwnForACutFlow()
    {
        using var client = new DnsOverQuicTestClient();

        IGracefulCutDatagramProtocolServer server = Assert.IsInstanceOfType<IGracefulCutDatagramProtocolServer>(Server(client));

        Assert.IsTrue(server.ClosesCutFlowsGracefully(new ListenUrl("dns", "127.0.0.1", 853) { IsImplicitTls = true }));
    }

    private static DnsOverQuicProtocolServer Server(DnsOverQuicTestClient client, TimeSpan? idleTimeout = null) =>
        new(DnsTestZones.LoadExample(), [client.SelfSignedCertificate()], client.Key, idleTimeout ?? TimeSpan.Zero);

    private static ExchangeContext Context(CancellationToken cancellationToken = default) =>
        DnsOverQuicConnectionServerTests.Context(new RecordingExchangeLog(), cancellationToken);

    private static ExchangeContext ShutdownContext(TimeProvider timeProvider, CancellationToken cancellationToken, CancellationToken shutdownToken) =>
        DnsOverQuicConnectionServerTests.Context(new RecordingExchangeLog(), cancellationToken) with
        {
            TimeProvider = timeProvider,
            ShutdownToken = shutdownToken,
        };
}
