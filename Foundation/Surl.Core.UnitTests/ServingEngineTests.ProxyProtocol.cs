using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Threading.Channels;
using Surl.Protocol.Abstractions;
using static Surl.Core.InMemoryConnectionWaits;

namespace Surl.Core;

// With ReadsProxyProtocolHeader set, the engine reads the PROXY protocol header before the exchange
// opens, before TLS and before the server (ADR-0239; BL-3121).
public sealed partial class ServingEngineTests
{
    private const string ProxyHeader = "PROXY TCP4 192.0.2.1 192.0.2.9 56324 443\r\n";
    private static readonly IPEndPoint ClaimedClient = new(IPAddress.Parse("192.0.2.1"), 56324);
    private static readonly IPEndPoint TransportPeer = new(IPAddress.Loopback, 50000);

    [TestMethod]
    public async Task ProxyProtocol_PlaintextServer_ReceivesOnlyTheBytesAfterTheHeader_AndSeesTheClaimedEndPoint()
    {
        await using var run = ProxyRun.Start(Http);
        var connection = ProxyClient(ProxyHeader + "hello");

        run.Listener.Connect(connection);
        var (exchange, received) = await run.NextExchangeAsync();
        await run.StopAsync();

        Assert.AreEqual("hello", received);
        Assert.AreEqual(ClaimedClient, exchange.Context.RemoteEndPoint);
        Assert.AreEqual(ClaimedClient, exchange.Connection.RemoteEndPoint);
        Assert.AreEqual(ClaimedClient, run.Logs.RemoteEndPointOf(1));
        CollectionAssert.Contains(
            run.Logs.LogOf(1).Notes.ToArray(), "PROXY protocol v1 header from 127.0.0.1:50000: client 192.0.2.1:56324.");
        var events = Drain(run.Subscription);
        var started = events.OfType<ExchangeStartedEvent>().Single();
        Assert.AreEqual(ClaimedClient, started.Client);
        Assert.AreEqual(TransportPeer, started.TransportClient);
        Assert.AreEqual("hello", Encoding.ASCII.GetString(events.OfType<ExchangeBytesEvent>().Single().Bytes.Span));
        Assert.AreEqual(5, events.OfType<ExchangeEndedEvent>().Single().ReceivedByteCount);
    }

    [TestMethod]
    public async Task ProxyProtocol_HeaderThatClaimsNoAddress_KeepsTheConnectionsOwn_AndNamesNoTransportClient()
    {
        await using var run = ProxyRun.Start(Http);

        run.Listener.Connect(ProxyClient("PROXY UNKNOWN\r\nhello"));
        var (exchange, received) = await run.NextExchangeAsync();
        await run.StopAsync();

        Assert.AreEqual("hello", received);
        Assert.AreEqual(TransportPeer, exchange.Context.RemoteEndPoint);
        Assert.IsNull(Drain(run.Subscription).OfType<ExchangeStartedEvent>().Single().TransportClient);
        CollectionAssert.Contains(
            run.Logs.LogOf(1).Notes.ToArray(), "PROXY protocol v1 header from 127.0.0.1:50000: no client address claimed.");
    }

    [TestMethod]
    public async Task ProxyProtocol_SettingOff_HandsTheServerTheHeaderAsItsFirstBytes()
    {
        await using var run = ProxyRun.Start(Http, readsHeader: false);

        run.Listener.Connect(ProxyClient(ProxyHeader));
        var (exchange, received) = await run.NextExchangeAsync();
        await run.StopAsync();

        Assert.AreEqual(ProxyHeader, received);
        Assert.AreEqual(TransportPeer, exchange.Context.RemoteEndPoint);
    }

    [TestMethod]
    public async Task ProxyProtocol_ImplicitTlsListenUrl_ReadsTheHeaderThenHandshakes()
    {
        await using var run = ProxyRun.Start(Https);
        var connection = ProxyClient(ProxyHeader + "hello");

        run.Listener.Connect(connection);
        var (exchange, received) = await run.NextExchangeAsync();
        await run.StopAsync();

        Assert.IsTrue(connection.UpgradeRequested);
        Assert.AreEqual("hello", received);
        Assert.AreSame(InMemoryConnection.DefaultUpgradeTlsSession, exchange.Connection.TlsSession);
        Assert.AreEqual(ClaimedClient, exchange.Connection.RemoteEndPoint);
    }

    [TestMethod]
    public async Task ProxyProtocol_ImplicitTlsListenUrl_HasReadTheHeaderWhenTheHandshakeFails()
    {
        await using var run = ProxyRun.Start(Https);
        var connection = new InMemoryConnection([Encoding.ASCII.GetBytes(ProxyHeader)], upgradeFails: true);

        run.Listener.Connect(connection);
        await WaitUntilDisposedAsync(connection);
        await run.StopAsync();

        var notes = run.Logs.LogOf(1).Notes.ToList();
        var header = notes.FindIndex(note => note.StartsWith("PROXY protocol v1 header", StringComparison.Ordinal));
        var handshake = notes.FindIndex(note => note.StartsWith("TLS handshake failed", StringComparison.Ordinal));
        Assert.IsTrue(header >= 0 && header < handshake, string.Join(" | ", notes));
    }

    [TestMethod]
    [DataRow("", ProxyProtocolHeaderReading.MissingReason)]
    [DataRow("GET / HTTP/1.1\r\n\r\n", ProxyProtocolHeaderReading.MissingReason)]
    [DataRow("PROXY TCP6 not-an-address not-an-address 1 2\r\n", ProxyProtocolHeaderReading.MalformedReason)]
    [DataRow("PROXY TCP4 192.0.2.1", ProxyProtocolHeaderReading.MalformedReason)]
    public async Task ProxyProtocol_MissingOrMalformedHeader_AbortsWithNothingSentAndNoExchange(string sent, string reason)
    {
        await using var run = ProxyRun.Start(Https);
        var connection = ProxyClient(sent);

        run.Listener.Connect(connection);
        await WaitUntilDisposedAsync(connection);
        await run.StopAsync();

        run.AssertRefused(connection, reason);
        Assert.IsFalse(connection.UpgradeRequested);
    }

    [TestMethod]
    [DataRow("", ProxyProtocolHeaderReading.MissingReason)]
    [DataRow("PROXY ", ProxyProtocolHeaderReading.MalformedReason)]
    public async Task ProxyProtocol_PeerResetsInTheHeader_IsRefusedAndTheFailureNoted(string sent, string reason)
    {
        await using var run = ProxyRun.Start(Http);
        var connection = ProxyClient(sent);

        run.Listener.Connect(new ResettingConnection(connection));
        await WaitUntilDisposedAsync(connection);
        await run.StopAsync();

        run.AssertRefused(connection, reason);
        StringAssert.StartsWith(
            run.Logs.NotesOutsideExchanges.First(), "Reading the PROXY protocol header from 127.0.0.1:50000 failed: ");
    }

    [TestMethod]
    public async Task ProxyProtocol_HeaderNotCompleteWithinTheHeadTimeout_IsRefusedAsLate()
    {
        await using var run = ProxyRun.Start(Http);
        var connection = ProxyClient("PROXY TCP4 ", halfCloses: false);

        run.Listener.Connect(connection);
        await run.Time.FirstTimerCreated.WaitAsync(Patience.Timeout);
        run.Time.Advance(ProxyRun.HeadTimeout - TimeSpan.FromTicks(1));
        Assert.IsFalse(connection.Disposed);
        run.Time.Advance(TimeSpan.FromTicks(1));
        await WaitUntilDisposedAsync(connection);
        await run.StopAsync();

        run.AssertRefused(connection, ProxyProtocolHeaderReading.TimedOutReason);
    }

    [TestMethod]
    public async Task ProxyProtocol_IdleTimeoutBeforeTheHeader_ClosesGracefullyWithANoteAndNoEvent()
    {
        var limits = ConnectionLimits.None with { IdleTimeout = TimeSpan.FromSeconds(2) };
        await using var run = ProxyRun.Start(Http, limits: limits);
        var connection = ProxyClient("", halfCloses: false);

        run.Listener.Connect(connection);
        await run.Time.TimersCreated(2).WaitAsync(Patience.Timeout);
        run.Time.Advance(TimeSpan.FromSeconds(2));
        await WaitUntilDisposedAsync(connection);
        await run.StopAsync();

        Assert.IsFalse(connection.Aborted);
        Assert.IsEmpty(Drain(run.Subscription));
        CollectionAssert.Contains(
            run.Logs.NotesOutsideExchanges.ToArray(),
            "Closed a connection from 127.0.0.1:50000 on http://127.0.0.1:8080/ before its PROXY protocol header was complete: IdleTimeout.");
    }

    [TestMethod]
    public async Task ProxyProtocol_PerAddressLimit_CountsTheTransportPeerNotTheClaim()
    {
        await using var run = ProxyRun.Start(Http, limits: ConnectionLimits.None with { MaxConnectionsPerAddress = 1 });
        var first = ProxyClient(ProxyHeader, halfCloses: false);
        var samePeerOtherClaim = ProxyClient("PROXY TCP4 192.0.2.2 192.0.2.9 1 443\r\n", halfCloses: false);
        var otherPeerSameClaim = ProxyClient(ProxyHeader, halfCloses: false, peer: PeerAddress(2));

        run.HoldExchanges = true;
        run.Listener.Connect(first);
        await run.NextExchangeAsync();
        run.Listener.Connect(samePeerOtherClaim);
        await WaitUntilDisposedAsync(samePeerOtherClaim);
        run.Listener.Connect(otherPeerSameClaim);
        var (second, _) = await run.NextExchangeAsync();
        await run.StopAsync();

        Assert.AreEqual(ClaimedClient, second.Context.RemoteEndPoint);
        CollectionAssert.Contains(
            run.Logs.NotesOutsideExchanges.ToArray(),
            "Refused a connection from 127.0.0.1:50000: past --max-connections-per-address 1.");
    }

    [TestMethod]
    public async Task ProxyProtocolConnection_ForwardsEveryMemberButTheRemoteEndPoint()
    {
        var inner = new ResettingConnection(new InMemoryConnection(["ab"u8.ToArray()]));
        var connection = new ProxyProtocolConnection(inner);
        Assert.AreEqual(TransportPeer, connection.RemoteEndPoint);
        Assert.IsNull(connection.ReplacedRemoteEndPoint);
        connection.Header = new ProxyProtocolHeader(1, ClaimedClient, ClaimedClient);
        using var lingering = new CancellationTokenSource();
        var judge = new NeverRefusingJudge();

        connection.EndLingeringCloseWhenCancelled(lingering.Token);
        connection.UseTlsLoginJudge(judge);
        var peeked = await connection.PeekByteAsync(TimeSpan.Zero, CancellationToken.None);
        var watched = await connection.WatchForPeerCloseAsync(64, CancellationToken.None);
        await connection.UpgradeToTlsAsync(CancellationToken.None);
        await connection.WriteAsync("x"u8.ToArray(), CancellationToken.None);
        await connection.CompleteWritesAsync(CancellationToken.None);

        Assert.AreEqual(ClaimedClient, connection.RemoteEndPoint);
        Assert.AreEqual(TransportPeer, connection.TransportRemoteEndPoint);
        Assert.AreEqual(inner.Inner.LocalEndPoint, connection.LocalEndPoint);
        Assert.AreEqual(lingering.Token, inner.LingeringCloseEnd);
        Assert.AreSame(judge, inner.Judge);
        Assert.AreEqual((byte)'a', peeked);
        Assert.AreEqual(PeerWatchOutcome.PeerClosed, watched);
        Assert.AreSame(inner.Inner.TlsSession, connection.TlsSession);
        CollectionAssert.AreEqual("x"u8.ToArray(), inner.Inner.WrittenBytes);
        Assert.IsTrue(inner.Inner.WritesCompleted);
        connection.Abort();
        await connection.DisposeAsync();
        Assert.IsTrue(inner.Inner.Aborted);
        Assert.IsTrue(inner.Inner.Disposed);
    }

    private static InMemoryConnection ProxyClient(string sent, bool halfCloses = true, EndPoint? peer = null) =>
        new([Encoding.ASCII.GetBytes(sent)], remoteEndPoint: peer ?? TransportPeer, peerHalfClosesWhenExhausted: halfCloses);

    private sealed class NeverRefusingJudge : ITlsLoginJudge
    {
        public ValueTask<bool> ShouldRefuseAsync(string account, CancellationToken cancellationToken) =>
            ValueTask.FromResult(false);

        public void Judged(string account, bool accepted)
        {
        }
    }

    // Reads as its inner connection does, except that the end of the script is a reset, not a half-close.
    private sealed class ResettingConnection(InMemoryConnection inner) : IConnection
    {
        public InMemoryConnection Inner => inner;

        public bool FailsToDispose { get; init; }

        public CancellationToken LingeringCloseEnd { get; private set; }

        public ITlsLoginJudge? Judge { get; private set; }

        public EndPoint LocalEndPoint => inner.LocalEndPoint;

        public EndPoint RemoteEndPoint => inner.RemoteEndPoint;

        public TlsSession? TlsSession => inner.TlsSession;

        public async ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken)
        {
            var count = await inner.ReadAsync(buffer, cancellationToken);

            return count > 0
                ? count
                : throw new IOException("Reset.", new SocketException((int)SocketError.ConnectionReset));
        }

        public ValueTask<byte?> PeekByteAsync(TimeSpan wait, CancellationToken cancellationToken) =>
            inner.PeekByteAsync(wait, cancellationToken);

        public ValueTask<PeerWatchOutcome> WatchForPeerCloseAsync(int maxBufferedBytes, CancellationToken cancellationToken) =>
            inner.WatchForPeerCloseAsync(maxBufferedBytes, cancellationToken);

        public ValueTask WriteAsync(ReadOnlyMemory<byte> bytes, CancellationToken cancellationToken) =>
            inner.WriteAsync(bytes, cancellationToken);

        public ValueTask CompleteWritesAsync(CancellationToken cancellationToken) => inner.CompleteWritesAsync(cancellationToken);

        public void Abort() => inner.Abort();

        public ValueTask<TlsSession> UpgradeToTlsAsync(CancellationToken cancellationToken) => inner.UpgradeToTlsAsync(cancellationToken);

        public void UseTlsLoginJudge(ITlsLoginJudge judge) => Judge = judge;

        public void EndLingeringCloseWhenCancelled(CancellationToken cancellationToken) => LingeringCloseEnd = cancellationToken;

        public async ValueTask DisposeAsync()
        {
            await inner.DisposeAsync();

            if (FailsToDispose)
            {
                throw new IOException("Already gone.");
            }
        }
    }

    // One engine on a manual clock whose server reads each connection to its end and reports the text.
    private sealed class ProxyRun : IAsyncDisposable
    {
        public static readonly TimeSpan HeadTimeout = TimeSpan.FromSeconds(10);

        private readonly Channel<(ServedExchange, string)> served = Channel.CreateUnbounded<(ServedExchange, string)>();
        private readonly CancellationTokenSource stop = new();
        private Task<SurlExitCode> serving = Task.FromResult(SurlExitCode.Ok);

        public ManualTimeProvider Time { get; } = new();

        public FakeExchangeLogFactory Logs { get; } = new();

        public FakeConnectionListener Listener { get; private set; } = null!;

        public SurlEventSubscription Subscription { get; private set; } = null!;

        /// <summary>Whether each exchange stays open, once reported, until the engine stops.</summary>
        public bool HoldExchanges { get; set; }

        public static ProxyRun Start(ListenUrl listenUrl, bool readsHeader = true, ConnectionLimits? limits = null)
        {
            var run = new ProxyRun();
            var factory = new FakeListenerFactory();
            var stream = new SurlEventStream(run.Time);
            run.Subscription = stream.Subscribe(new SurlEventSubscriptionOptions { IncludeBytes = true });
            var server = new FakeConnectionProtocolServer(run.ServeAsync, listenUrl.Scheme);
            var engine = new ServingEngine(
                factory, [server], run.Logs, run.Time, GracePeriod, limits ?? ConnectionLimits.None,
                RefusingDataConnectionOpener.Instance, ExchangeLimits.Default with { HeadTimeout = HeadTimeout }, stream)
            {
                ReadsProxyProtocolHeader = readsHeader,
            };
            run.serving = engine.ServeAsync([listenUrl], run.stop.Token);
            run.Listener = factory.ListenerFor(listenUrl);

            return run;
        }

        public Task<(ServedExchange Exchange, string Received)> NextExchangeAsync() =>
            served.Reader.ReadAsync().AsTask().WaitAsync(Patience.Timeout);

        public async Task StopAsync()
        {
            HoldExchanges = false;
            await stop.CancelAsync();
            Time.Advance(GracePeriod);
            Assert.AreEqual(SurlExitCode.Ok, await serving.WaitAsync(Patience.Timeout));
        }

        // Refused: aborted, nothing sent, no exchange, one peer_refused naming the transport peer.
        public void AssertRefused(InMemoryConnection connection, string reason)
        {
            Assert.IsTrue(connection.Aborted);
            Assert.IsEmpty(connection.WrittenBytes);
            var refused = (PeerRefusedEvent)Drain(Subscription).Single();
            Assert.AreEqual(TransportPeer, refused.Client);
            Assert.AreEqual(reason, refused.Reason);
            StringAssert.EndsWith(Logs.NotesOutsideExchanges.Last(), $": {reason}.");
        }

        public async ValueTask DisposeAsync()
        {
            stop.Dispose();
            await Subscription.DisposeAsync();
        }

        private async Task ServeAsync(IConnection connection, ExchangeContext context)
        {
            var received = new StringBuilder();
            var buffer = new byte[256];
            var exchange = new ServedExchange(connection, context);

            if (HoldExchanges)
            {
                served.Writer.TryWrite((exchange, ""));
                await connection.ReadAsync(buffer, context.CancellationToken);
                return;
            }

            for (int count; (count = await connection.ReadAsync(buffer, context.CancellationToken)) > 0;)
            {
                received.Append(Encoding.ASCII.GetString(buffer, 0, count));
            }

            served.Writer.TryWrite((exchange, received.ToString()));
        }
    }
}
