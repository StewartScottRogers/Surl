using Surl.Protocol.Abstractions;

namespace Surl.Core;

// An Accept-stage delay's hold ends only once its peer-close watch has finished (ADR-0141,
// amendment 5; BL-2269).
public sealed partial class ServingEngineTests
{
    private static readonly TimeSpan ShortHold = TimeSpan.FromSeconds(5);

    private static ServingEngine CreateShortHoldEngine(
        FakeListenerFactory factory, ManualTimeProvider time, FakeExchangeLogFactory logs, FakeConnectionProtocolServer server)
    {
        var plan = new FaultPlan();
        plan.Add(new FaultRule("x", FaultKind.Delay) { DelayMilliseconds = (int)ShortHold.TotalMilliseconds });

        return CreateFaultingEngine(factory, time, logs, DiscardingSurlEventPublisher.Instance, plan, server);
    }

    [TestMethod]
    [DataRow("http")]
    [DataRow("https")]
    public async Task ServeAsync_AcceptDelayWhoseCancelledWatchIsStillRunning_StartsNeitherHandshakeNorServerUntilItFinishes(
        string scheme)
    {
        var factory = new FakeListenerFactory();
        var time = new ManualTimeProvider();
        var server = new FakeConnectionProtocolServer(scheme);
        var engine = CreateShortHoldEngine(factory, time, new FakeExchangeLogFactory(), server);
        var listenUrl = scheme == "https" ? HttpsListenUrl : Http;
        var connection = new SlowUnwindingWatchConnection();
        using var stop = new CancellationTokenSource();
        var serving = engine.ServeAsync([listenUrl], stop.Token);

        factory.ListenerFor(listenUrl).Connect(connection);
        await connection.WatchStarted.WaitAsync(Patience.Timeout);
        await time.TimersCreated(1).WaitAsync(Patience.Timeout);
        time.Advance(ShortHold);
        await connection.WatchCancelled.WaitAsync(Patience.Timeout);
        var upgradedEarly = connection.UpgradeRequested;
        var servedEarly = server.TryTakeExchange(out _);
        connection.FinishWatchAsCancelled();
        await server.NextExchangeAsync();
        await stop.CancelAsync();
        await serving.WaitAsync(Patience.Timeout);

        Assert.IsFalse(upgradedEarly);
        Assert.IsFalse(servedEarly);
        Assert.IsFalse(connection.UsedWhileWatching);
        Assert.AreEqual(listenUrl.IsImplicitTls, connection.UpgradeRequested);
    }

    [TestMethod]
    public async Task ServeAsync_ImplicitHandshakeAfterAnAcceptDelay_Completes_AndLeavesTheServerTheWholeHeadTimeout()
    {
        var factory = new FakeListenerFactory();
        var time = new ManualTimeProvider();
        var logs = new FakeExchangeLogFactory();
        var server = new FakeConnectionProtocolServer("https");
        var engine = CreateShortHoldEngine(factory, time, logs, server);
        var connection = new InMemoryConnection([], peerHalfClosesWhenExhausted: false);
        using var stop = new CancellationTokenSource();
        var serving = engine.ServeAsync([HttpsListenUrl], stop.Token);

        factory.ListenerFor(HttpsListenUrl).Connect(connection);
        await time.TimersCreated(1).WaitAsync(Patience.Timeout);
        time.Advance(ShortHold);
        var exchange = await server.NextExchangeAsync();
        var left = exchange.Context.GetFirstHeadTimeLeft();
        await stop.CancelAsync();
        await serving.WaitAsync(Patience.Timeout);

        Assert.AreSame(InMemoryConnection.DefaultUpgradeTlsSession, exchange.Connection.TlsSession);
        Assert.AreEqual(HeadTimeout, left);
        Assert.IsFalse(logs.LogOf(1).Notes.Any(note => note.Contains("protocol server threw", StringComparison.Ordinal)));
    }

    [TestMethod]
    [DataRow(PeerWatchOutcome.PeerClosed)]
    [DataRow(PeerWatchOutcome.PeerReset)]
    public async Task ServeAsync_WatchReportsThePeerLeftAfterTheAcceptDelayRanOut_GoesOnToTheHandshakeAndTheServer(
        PeerWatchOutcome outcome)
    {
        var factory = new FakeListenerFactory();
        var time = new ManualTimeProvider();
        var logs = new FakeExchangeLogFactory();
        var server = new FakeConnectionProtocolServer("https");
        var engine = CreateShortHoldEngine(factory, time, logs, server);
        var connection = new SlowUnwindingWatchConnection();
        using var stop = new CancellationTokenSource();
        var serving = engine.ServeAsync([HttpsListenUrl], stop.Token);

        factory.ListenerFor(HttpsListenUrl).Connect(connection);
        await connection.WatchStarted.WaitAsync(Patience.Timeout);
        await time.TimersCreated(1).WaitAsync(Patience.Timeout);
        time.Advance(ShortHold);
        await connection.WatchCancelled.WaitAsync(Patience.Timeout);
        connection.FinishWatch(outcome);
        await server.NextExchangeAsync();
        await stop.CancelAsync();
        await serving.WaitAsync(Patience.Timeout);

        Assert.IsTrue(connection.UpgradeRequested);
        Assert.IsFalse(connection.UsedWhileWatching);
        Assert.IsFalse(connection.Aborted);
        Assert.IsFalse(logs.LogOf(1).Notes.Any(note => note.Contains("during the hold", StringComparison.Ordinal)));
    }

    [TestMethod]
    public async Task ServeAsync_ShutdownDuringAnAcceptDelay_EndsTheExchangeOnceTheWatchHasFinished()
    {
        var factory = new FakeListenerFactory();
        var time = new ManualTimeProvider();
        var logs = new FakeExchangeLogFactory();
        var plan = new FaultPlan();
        plan.Add(new FaultRule("x", FaultKind.Delay) { DelayMilliseconds = 600000 });
        var server = new FakeConnectionProtocolServer("http");
        var engine = new ServingEngine(
            factory, [server], logs, time, TimeSpan.Zero, ConnectionLimits.None,
            RefusingDataConnectionOpener.Instance, ExchangeLimits.Default, DiscardingSurlEventPublisher.Instance, plan);
        var connection = new SlowUnwindingWatchConnection();
        using var stop = new CancellationTokenSource();
        var serving = engine.ServeAsync([Http], stop.Token);

        factory.ListenerFor(Http).Connect(connection);
        await connection.WatchStarted.WaitAsync(Patience.Timeout);
        await stop.CancelAsync();
        await connection.WatchCancelled.WaitAsync(Patience.Timeout);
        var disposedEarly = connection.Disposed;
        connection.FinishWatchAsCancelled();
        await serving.WaitAsync(Patience.Timeout);

        Assert.IsFalse(disposedEarly);
        Assert.IsTrue(connection.Disposed);
        Assert.IsFalse(server.TryTakeExchange(out _));
        CollectionAssert.Contains(logs.LogOf(1).Notes.ToList(), "Exchange 1 cancelled at shutdown.");
    }
}
