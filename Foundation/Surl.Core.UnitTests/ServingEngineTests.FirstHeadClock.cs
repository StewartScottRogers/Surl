using Surl.Protocol.Abstractions;

namespace Surl.Core;

// The start of the first head clock on each exchange's context (BL-2246, ADR-0006, Amendment 6).
public sealed partial class ServingEngineTests
{
    private static readonly TimeSpan HeadTimeout = ExchangeLimits.Default.HeadTimeout;

    [TestMethod]
    public async Task ServeAsync_CleartextConnection_CarriesTheFirstHeadClocksStart_WithTheWholeHeadTimeoutLeft()
    {
        var factory = new FakeListenerFactory();
        var time = new ManualTimeProvider();
        var server = new FakeConnectionProtocolServer("http");
        var engine = CreateEngine(factory, time, new FakeExchangeLogFactory(), server);
        using var stop = new CancellationTokenSource();
        var serving = engine.ServeAsync([Http], stop.Token);
        time.Advance(TimeSpan.FromSeconds(100));

        factory.ListenerFor(Http).Connect(new InMemoryConnection([]));
        var exchange = await server.NextExchangeAsync();
        var start = exchange.Context.FirstHeadClockStartTimestamp;
        var leftWhenSeen = exchange.Context.GetFirstHeadTimeLeft();
        var timestampWhenSeen = time.GetTimestamp();
        time.Advance(TimeSpan.FromSeconds(1));
        var leftASecondLater = exchange.Context.GetFirstHeadTimeLeft();
        await stop.CancelAsync();
        await serving.WaitAsync(Patience.Timeout);

        Assert.AreEqual(timestampWhenSeen, start);
        Assert.AreEqual(HeadTimeout, leftWhenSeen);
        Assert.AreEqual(HeadTimeout - TimeSpan.FromSeconds(1), leftASecondLater);
    }

    [TestMethod]
    public async Task ServeAsync_ImplicitHandshakeTakingFiveSeconds_LeavesTheServerTheHeadTimeoutLessThem()
    {
        var factory = new FakeListenerFactory();
        var time = new ManualTimeProvider();
        var server = new FakeConnectionProtocolServer("https");
        var engine = CreateEngine(factory, time, new FakeExchangeLogFactory(), server);
        var connection = new PendingHandshakeConnection();
        using var stop = new CancellationTokenSource();
        var serving = engine.ServeAsync([HttpsListenUrl], stop.Token);

        factory.ListenerFor(HttpsListenUrl).Connect(connection);
        await connection.HandshakeStarted.WaitAsync(Patience.Timeout);
        time.Advance(TimeSpan.FromSeconds(5));
        connection.CompleteHandshake();
        var exchange = await server.NextExchangeAsync();
        var left = exchange.Context.GetFirstHeadTimeLeft();
        await stop.CancelAsync();
        await serving.WaitAsync(Patience.Timeout);

        Assert.AreEqual(HeadTimeout - TimeSpan.FromSeconds(5), left);
    }

    [TestMethod]
    public async Task ServeAsync_AcceptDelayRule_LeavesTheServerTheWholeHeadTimeoutAfterTheHold()
    {
        var factory = new FakeListenerFactory();
        var time = new ManualTimeProvider();
        var plan = new FaultPlan();
        plan.Add(new FaultRule("x", FaultKind.Delay) { DelayMilliseconds = 5000 });
        var server = new FakeConnectionProtocolServer("http");
        var engine = CreateFaultingEngine(
            factory, time, new FakeExchangeLogFactory(), DiscardingSurlEventPublisher.Instance, plan, server);
        using var stop = new CancellationTokenSource();
        var serving = engine.ServeAsync([Http], stop.Token);

        factory.ListenerFor(Http).Connect(new InMemoryConnection([], peerHalfClosesWhenExhausted: false));
        await time.TimersCreated(1).WaitAsync(Patience.Timeout);
        time.Advance(TimeSpan.FromSeconds(5));
        var exchange = await server.NextExchangeAsync();
        var start = exchange.Context.FirstHeadClockStartTimestamp;
        var left = exchange.Context.GetFirstHeadTimeLeft();
        await stop.CancelAsync();
        await serving.WaitAsync(Patience.Timeout);

        Assert.AreEqual(time.GetTimestamp(), start);
        Assert.AreEqual(HeadTimeout, left);
    }

    [TestMethod]
    public async Task ServeAsync_ImplicitHandshakeStalledAfterAnAcceptDelay_EndsAHeadTimeoutAfterTheHold()
    {
        var factory = new FakeListenerFactory();
        var time = new ManualTimeProvider();
        var logs = new FakeExchangeLogFactory();
        var plan = new FaultPlan();
        plan.Add(new FaultRule("x", FaultKind.Delay) { DelayMilliseconds = 5000 });
        var server = new FakeConnectionProtocolServer("https");
        var engine = CreateFaultingEngine(factory, time, logs, DiscardingSurlEventPublisher.Instance, plan, server);
        var connection = new PendingHandshakeConnection();
        using var stop = new CancellationTokenSource();
        var serving = engine.ServeAsync([HttpsListenUrl], stop.Token);

        factory.ListenerFor(HttpsListenUrl).Connect(connection);
        await time.TimersCreated(1).WaitAsync(Patience.Timeout);
        time.Advance(TimeSpan.FromSeconds(5));
        await connection.HandshakeStarted.WaitAsync(Patience.Timeout);
        time.Advance(HeadTimeout - TimeSpan.FromTicks(1));
        var cancelledEarly = connection.HandshakeCancelled.IsCompleted;
        time.Advance(TimeSpan.FromTicks(1));
        await connection.Disposed.WaitAsync(Patience.Timeout);
        await stop.CancelAsync();
        await serving.WaitAsync(Patience.Timeout);

        Assert.IsFalse(cancelledEarly);
        Assert.IsTrue(connection.HandshakeCancelled.IsCompleted);
        Assert.IsFalse(server.TryTakeExchange(out _));
    }

    [TestMethod]
    public async Task ServeAsync_AcceptDropRuleWithAfterBytes_StillCarriesTheFirstHeadClocksStart()
    {
        var factory = new FakeListenerFactory();
        var time = new ManualTimeProvider();
        var plan = new FaultPlan();
        plan.Add(new FaultRule("x", FaultKind.Drop) { AfterBytes = 10 });
        var server = new FakeConnectionProtocolServer("http");
        var engine = CreateFaultingEngine(
            factory, time, new FakeExchangeLogFactory(), DiscardingSurlEventPublisher.Instance, plan, server);
        using var stop = new CancellationTokenSource();
        var serving = engine.ServeAsync([Http], stop.Token);

        factory.ListenerFor(Http).Connect(new InMemoryConnection([]));
        var exchange = await server.NextExchangeAsync();
        await stop.CancelAsync();
        await serving.WaitAsync(Patience.Timeout);

        Assert.AreEqual(time.GetTimestamp(), exchange.Context.FirstHeadClockStartTimestamp);
    }

    [TestMethod]
    public async Task ServeAsync_DatagramFlow_CarriesNoFirstHeadClockStart()
    {
        var factory = new FakeListenerFactory();
        var server = new FakeDatagramProtocolServer("tftp");
        var engine = CreateEngine(factory, new ManualTimeProvider(), new FakeExchangeLogFactory(), server);
        using var stop = new CancellationTokenSource();
        var serving = engine.ServeAsync([Tftp], stop.Token);

        factory.DatagramListenerFor(Tftp).Open(new FakeDatagramFlow(ReadRequest));
        var served = await server.NextFlowAsync();
        await stop.CancelAsync();
        await serving.WaitAsync(Patience.Timeout);

        Assert.IsNull(served.Context.FirstHeadClockStartTimestamp);
    }
}
