using Surl.Protocol.Abstractions;

namespace Surl.Core;

// ADR-0237: the token that ends a lingering close reaches data connections too.

// ADR-0237: what a stop does to open exchanges and to their connections' lingering closes, for a chosen grace period.
public sealed partial class ServingEngineTests
{
    [TestMethod]
    public async Task ServeAsync_ShutdownGraceOfZero_CancelsAnOpenExchangeWithoutTheClockMoving()
    {
        var factory = new FakeListenerFactory();
        var logs = new FakeExchangeLogFactory();
        var server = new FakeConnectionProtocolServer(
            (_, context) => Task.Delay(Timeout.InfiniteTimeSpan, context.CancellationToken), "http");
        using var stop = new CancellationTokenSource();
        var serving = CreateEngine(factory, new ManualTimeProvider(), logs, TimeSpan.Zero, server).ServeAsync([Http], stop.Token);
        factory.ListenerFor(Http).Connect(new LingerRecordingConnection());
        await server.NextExchangeAsync();

        await stop.CancelAsync();
        var exitCode = await serving.WaitAsync(Patience.Timeout);

        Assert.AreEqual(SurlExitCode.Ok, exitCode);
        CollectionAssert.Contains(logs.LogOf(1).Notes.ToList(), "Exchange 1 cancelled at shutdown.");
    }

    [TestMethod]
    public async Task ServeAsync_ShutdownGraceOfZero_EndsALingeringCloseAtOnce()
    {
        var factory = new FakeListenerFactory();
        var server = new FakeConnectionProtocolServer("http");
        var connection = new LingerRecordingConnection(clientNeverHalfCloses: true);
        using var stop = new CancellationTokenSource();
        var serving = CreateEngine(factory, new ManualTimeProvider(), new FakeExchangeLogFactory(), TimeSpan.Zero, server)
            .ServeAsync([Http], stop.Token);
        factory.ListenerFor(Http).Connect(connection);
        await connection.WhenDisposing.WaitAsync(Patience.Timeout);

        await stop.CancelAsync();

        Assert.AreEqual(SurlExitCode.Ok, await serving.WaitAsync(Patience.Timeout));
        Assert.IsTrue(connection.LingeringCloseEnd.IsCancellationRequested);
    }

    [TestMethod]
    public async Task ServeAsync_ExchangeThatEndsWhenGivenUp_LeavesItsLingeringCloseAlone()
    {
        var time = new ManualTimeProvider();
        var factory = new FakeListenerFactory();
        var server = new FakeConnectionProtocolServer(
            (_, context) => Task.Delay(Timeout.InfiniteTimeSpan, context.CancellationToken), "http");
        var connection = new LingerRecordingConnection();
        using var stop = new CancellationTokenSource();
        var serving = CreateEngine(factory, time, new FakeExchangeLogFactory(), GracePeriod, server).ServeAsync([Http], stop.Token);
        factory.ListenerFor(Http).Connect(connection);
        await server.NextExchangeAsync();

        await stop.CancelAsync();
        await time.FirstTimerCreated.WaitAsync(Patience.Timeout);
        time.Advance(GracePeriod);
        await serving.WaitAsync(Patience.Timeout);

        Assert.IsTrue(connection.LingeringCloseEnd.CanBeCanceled);
        Assert.IsFalse(connection.LingeringCloseEnd.IsCancellationRequested);
    }

    [TestMethod]
    public async Task ServeAsync_LingeringCloseStillOpenAGracePeriodAfterGivingUp_IsEnded()
    {
        var time = new ManualTimeProvider();
        var factory = new FakeListenerFactory();
        var connection = new LingerRecordingConnection(clientNeverHalfCloses: true);
        using var stop = new CancellationTokenSource();
        var serving = CreateEngine(factory, time, new FakeExchangeLogFactory(), GracePeriod, new FakeConnectionProtocolServer("http"))
            .ServeAsync([Http], stop.Token);
        factory.ListenerFor(Http).Connect(connection);
        await connection.WhenDisposing.WaitAsync(Patience.Timeout);

        await stop.CancelAsync();
        await time.TimersCreated(1).WaitAsync(Patience.Timeout);
        time.Advance(GracePeriod);
        await time.TimersCreated(2).WaitAsync(Patience.Timeout);
        time.Advance(GracePeriod);
        await serving.WaitAsync(Patience.Timeout);

        Assert.IsTrue(connection.LingeringCloseEnd.IsCancellationRequested);
    }

    private static ServingEngine CreateEngine(
        FakeListenerFactory factory, TimeProvider time, FakeExchangeLogFactory logs, TimeSpan grace, params IProtocolServer[] servers) =>
        new(factory, servers, logs, time, grace, ConnectionLimits.None);
}
