using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Threading.Channels;
using Surl.Protocol.Abstractions;

namespace Surl.Core;

// With ReadsProxyProtocolHeader set, a passive data connection begins with a PROXY protocol header too, and the
// data checks keep the real peer (ADR-0239, sections 2 to 5; BL-3191).
public sealed partial class ServingEngineTests
{
    private const string DataHeader = "PROXY TCP4 192.0.2.1 192.0.2.9 61663 61660\r\n";
    private static readonly IPEndPoint DataPeer = new(IPAddress.Loopback, 50001);
    private static readonly IPEndPoint PassiveAddress = new(IPAddress.Loopback, 40000);

    [TestMethod]
    [DataRow(true, ProxyHeader, DisplayName = "A header that claims another client")]
    [DataRow(true, "PROXY UNKNOWN\r\n", DisplayName = "A header that claims no address")]
    [DataRow(false, "", DisplayName = "No header read")]
    public async Task ProxyProtocolData_TransportRemoteEndPoint_IsTheRealPeer(bool readsHeader, string header)
    {
        await using var run = ProxyRun.Start(Http, readsHeader);

        run.Listener.Connect(ProxyClient(header));
        var (exchange, _) = await run.NextExchangeAsync();
        await run.StopAsync();

        Assert.AreEqual(TransportPeer, exchange.Context.TransportRemoteEndPoint);
        Assert.AreEqual(header == ProxyHeader ? ClaimedClient : TransportPeer, exchange.Context.RemoteEndPoint);
    }

    [TestMethod]
    public async Task ProxyProtocolData_PassiveConnection_HasItsHeaderReadBeforeTls_AndTheServerSeesOnlyTheRest()
    {
        var data = DataClient(DataHeader + "abc");

        var (received, notes, events) = await TransferOverAPassiveConnectionAsync(data, readsHeader: true);

        Assert.AreEqual("abc", received);
        Assert.IsTrue(data.UpgradeRequested);
        var header = notes.IndexOf("PROXY protocol v1 header from 127.0.0.1:50001: client 192.0.2.1:61663.");
        var opened = notes.IndexOf("Data connection opened: passive from 127.0.0.1:50001.");
        Assert.IsTrue(header >= 0 && header < opened, string.Join(" | ", notes));
        Assert.AreEqual("abc", Encoding.ASCII.GetString(events.OfType<ExchangeBytesEvent>().Single().Bytes.Span));
    }

    [TestMethod]
    public async Task ProxyProtocolData_SettingOff_HandsTheServerTheHeaderAsTheDataItIs()
    {
        var data = DataClient(DataHeader + "abc");

        var (received, _, _) = await TransferOverAPassiveConnectionAsync(data, readsHeader: false);

        Assert.AreEqual(DataHeader + "abc", received);
    }

    [TestMethod]
    [DataRow("", ProxyProtocolHeaderReading.MissingReason)]
    [DataRow("abc\r\n", ProxyProtocolHeaderReading.MissingReason)]
    [DataRow("PROXY TCP4 nonsense\r\n", ProxyProtocolHeaderReading.MalformedReason)]
    public async Task ProxyProtocolData_MissingOrMalformedHeader_ClosesTheConnectionAndOpensNone(string sent, string reason)
    {
        var data = DataClient(sent);

        var (failure, log) = await AcceptExpectingFailureAsync(data, data);

        Assert.AreEqual(DataConnectionFailure.Refused, failure.Failure);
        AssertClosedUnopened(data, log, reason);
    }

    [TestMethod]
    [DataRow("", ProxyProtocolHeaderReading.MissingReason)]
    [DataRow("PROXY ", ProxyProtocolHeaderReading.MalformedReason)]
    public async Task ProxyProtocolData_PeerResetsInTheHeader_ClosesTheConnectionAndNotesWhy(string sent, string reason)
    {
        var data = DataClient(sent);

        var (failure, log) = await AcceptExpectingFailureAsync(new ResettingConnection(data), data);

        Assert.AreEqual(DataConnectionFailure.Refused, failure.Failure);
        AssertClosedUnopened(data, log, reason);
        Assert.IsTrue(log.Entries.Any(entry => entry.Text.StartsWith("Reading the PROXY protocol header failed: ", StringComparison.Ordinal)));
    }

    [TestMethod]
    public async Task ProxyProtocolData_ARefusedConnectionThatFailsToDispose_IsStillRefused()
    {
        var data = DataClient("abc\r\n");

        var (failure, log) = await AcceptExpectingFailureAsync(new ResettingConnection(data) { FailsToDispose = true }, data);

        Assert.AreEqual(DataConnectionFailure.Refused, failure.Failure);
        AssertClosedUnopened(data, log, ProxyProtocolHeaderReading.MissingReason);
    }

    [TestMethod]
    public async Task ProxyProtocolData_HeaderNotCompleteWithinTheAcceptTimeout_ClosesTheConnection()
    {
        var time = new ManualTimeProvider();
        var data = DataClient("PROXY TCP4 ", halfCloses: false);
        var log = new RecordingExchangeLog();
        using var deadlines = new ExchangeDeadlines(ConnectionLimits.None, time, CancellationToken.None);
        await using var dataConnections = ProxiedDataConnections(data, log, deadlines, time);
        var listener = await dataConnections.StartPassiveListenerAsync(PassiveAddress, TransportPeer, CancellationToken.None);

        var accepting = listener.AcceptAsync(TimeSpan.FromSeconds(30), CancellationToken.None).AsTask();
        time.Advance(TimeSpan.FromSeconds(30) - TimeSpan.FromTicks(1));
        Assert.IsFalse(accepting.IsCompleted);
        time.Advance(TimeSpan.FromTicks(1));
        var failure = await Assert.ThrowsExactlyAsync<DataConnectionException>(() => accepting.WaitAsync(Patience.Timeout));

        Assert.AreEqual(DataConnectionFailure.TimedOut, failure.Failure);
        AssertClosedUnopened(data, log, ProxyProtocolHeaderReading.TimedOutReason);
    }

    [TestMethod]
    public async Task ProxyProtocolData_ExchangeCancelledInTheHeader_DisposesTheConnectionAndIsCancelled()
    {
        var time = new ManualTimeProvider();
        var data = DataClient("", halfCloses: false);
        var log = new RecordingExchangeLog();
        using var deadlines = new ExchangeDeadlines(ConnectionLimits.None, time, CancellationToken.None);
        await using var dataConnections = ProxiedDataConnections(data, log, deadlines, time);
        var listener = await dataConnections.StartPassiveListenerAsync(PassiveAddress, TransportPeer, CancellationToken.None);
        using var exchangeEnd = new CancellationTokenSource();

        var accepting = listener.AcceptAsync(TimeSpan.FromSeconds(30), exchangeEnd.Token).AsTask();
        await exchangeEnd.CancelAsync();

        await Assert.ThrowsAsync<OperationCanceledException>(() => accepting.WaitAsync(Patience.Timeout));
        Assert.IsTrue(data.Disposed);
        Assert.IsFalse(data.Aborted);
    }

    [TestMethod]
    public async Task ProxyProtocolData_ActiveConnection_HasNoHeaderToRead()
    {
        var data = DataClient("abc");
        var opener = new InMemoryDataConnections().ScriptActiveConnection(data);
        var time = new ManualTimeProvider();
        using var deadlines = new ExchangeDeadlines(ConnectionLimits.None, time, CancellationToken.None);
        await using var dataConnections = new ExchangeDataConnections(opener, new RecordingExchangeLog(), deadlines)
        {
            ProxyProtocolHeaderClock = time,
        };

        var connection = await dataConnections.ConnectActiveAsync(TransportPeer, DataPeer, TimeSpan.FromSeconds(30), CancellationToken.None);
        var buffer = new byte[16];
        var count = await connection.ReadAsync(buffer, CancellationToken.None);

        Assert.AreEqual("abc", Encoding.ASCII.GetString(buffer, 0, count));
    }

    private static InMemoryConnection DataClient(string sent, bool halfCloses = true) =>
        new([Encoding.ASCII.GetBytes(sent)], PassiveAddress, DataPeer, peerHalfClosesWhenExhausted: halfCloses);

    private static ExchangeDataConnections ProxiedDataConnections(
        IConnection accepted, IExchangeLog log, ExchangeDeadlines deadlines, TimeProvider time) =>
        new(new InMemoryDataConnections().ScriptPassiveListener(PassiveAddress, accepted), log, deadlines)
        {
            ProxyProtocolHeaderClock = time,
        };

    private static async Task<(DataConnectionException Failure, RecordingExchangeLog Log)> AcceptExpectingFailureAsync(
        IConnection accepted, InMemoryConnection data)
    {
        var time = new ManualTimeProvider();
        var log = new RecordingExchangeLog();
        using var deadlines = new ExchangeDeadlines(ConnectionLimits.None, time, CancellationToken.None);
        await using var dataConnections = ProxiedDataConnections(accepted, log, deadlines, time);
        var listener = await dataConnections.StartPassiveListenerAsync(PassiveAddress, TransportPeer, CancellationToken.None);

        var failure = await Assert.ThrowsExactlyAsync<DataConnectionException>(
            () => listener.AcceptAsync(TimeSpan.FromSeconds(30), CancellationToken.None).AsTask());
        Assert.IsTrue(data.Disposed, "Closed at once, not left for the exchange's end.");

        return (failure, log);
    }

    private static void AssertClosedUnopened(InMemoryConnection data, RecordingExchangeLog log, string reason)
    {
        Assert.IsTrue(data.Aborted);
        Assert.IsTrue(data.Disposed);
        Assert.IsEmpty(data.WrittenBytes);
        var notes = log.Entries.Select(entry => entry.Text).ToList();
        CollectionAssert.Contains(notes, $"Closed the data connection from 127.0.0.1:50001: {reason}.");
        Assert.IsFalse(notes.Any(note => note.StartsWith("Data connection opened", StringComparison.Ordinal)));
    }

    // One exchange on a real engine whose server accepts a passive data connection, upgrades it to TLS and
    // reads it to its end.
    private static async Task<(string Received, List<string> Notes, IReadOnlyList<SurlEvent> Events)> TransferOverAPassiveConnectionAsync(
        InMemoryConnection data, bool readsHeader)
    {
        var time = new ManualTimeProvider();
        var factory = new FakeListenerFactory();
        var logs = new FakeExchangeLogFactory();
        var stream = new SurlEventStream(time);
        await using var subscription = stream.Subscribe(new SurlEventSubscriptionOptions { IncludeBytes = true });
        var received = Channel.CreateUnbounded<string>();
        var server = new FakeConnectionProtocolServer(
            async (_, context) =>
            {
                var listener = await context.DataConnections.StartPassiveListenerAsync(
                    PassiveAddress, context.TransportRemoteEndPoint, context.CancellationToken);
                var connection = await listener.AcceptAsync(TimeSpan.FromSeconds(30), context.CancellationToken);
                await connection.UpgradeToTlsAsync(context.CancellationToken);
                var text = new StringBuilder();
                var buffer = new byte[256];
                for (int count; (count = await connection.ReadAsync(buffer, context.CancellationToken)) > 0;)
                {
                    text.Append(Encoding.ASCII.GetString(buffer, 0, count));
                }

                received.Writer.TryWrite(text.ToString());
            },
            Http.Scheme);
        var engine = new ServingEngine(
            factory, [server], logs, time, GracePeriod, ConnectionLimits.None,
            new InMemoryDataConnections().ScriptPassiveListener(PassiveAddress, data), ExchangeLimits.Default, stream)
        {
            ReadsProxyProtocolHeader = readsHeader,
        };
        using var stop = new CancellationTokenSource();
        var serving = engine.ServeAsync([Http], stop.Token);

        factory.ListenerFor(Http).Connect(ProxyClient(readsHeader ? ProxyHeader : ""));
        var result = await received.Reader.ReadAsync().AsTask().WaitAsync(Patience.Timeout);
        await stop.CancelAsync();
        time.Advance(GracePeriod);
        await serving.WaitAsync(Patience.Timeout);

        return (result, logs.LogOf(1).Notes.ToList(), Drain(subscription));
    }
}
