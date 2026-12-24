using Surl.Protocol.Abstractions;

namespace Surl.Core;

/// <summary>
/// Besides refused peers, a connection dropped before it becomes an exchange is noted (BL-2984). A listener that closes a connection for its peer (ADR-0218, decision 6) reports it through the engine, which
/// publishes a <see cref="PeerRefusedEvent"/> and notes it outside any exchange.
/// </summary>
[TestClass]
public sealed class ServingEnginePeerRefusalTests
{
    private static readonly ListenUrl Http = new("http", "localhost", 8080);

    public TestContext TestContext { get; set; } = null!;

    [TestMethod]
    public async Task ServeAsync_ListenerReportsARefusedPeer_PublishesOnePeerRefusedEventAndNotesIt()
    {
        var factory = new FakeListenerFactory();
        var logs = new FakeExchangeLogFactory();
        var events = new RecordingSurlEventPublisher();
        var server = new FakeConnectionProtocolServer((_, _) => Task.CompletedTask, "http");
        var engine = new ServingEngine(
            factory, [server], logs, new ManualTimeProvider(), TimeSpan.Zero, ConnectionLimits.Default,
            RefusingDataConnectionOpener.Instance, ExchangeLimits.Default, events);
        using var stop = new CancellationTokenSource();
        var serving = engine.ServeAsync([Http], stop.Token);
        var report = await factory.ListenerFor(Http).WhenAskedToReportRefusals.WaitAsync(TestContext.CancellationToken);
        var peer = VmSocketPeer.ForHyperV(Guid.Parse("11111111-1111-1111-1111-111111111111"), Guid.Parse("22222222-2222-2222-2222-222222222222"));

        report(peer, PeerRefusedEvent.WrongVirtualMachine);
        report(null, PeerRefusedEvent.PeerUnreadable);

        var published = events.Events.OfType<PeerRefusedEvent>().ToArray();
        Assert.HasCount(2, published);
        Assert.AreEqual("http://localhost:8080/", published[0].ListenUrl);
        Assert.AreEqual("http", published[0].Scheme);
        Assert.AreSame(peer, published[0].Client);
        Assert.AreEqual(PeerRefusedEvent.WrongVirtualMachine, published[0].Reason);
        Assert.IsNull(published[1].Client);
        Assert.AreEqual(PeerRefusedEvent.PeerUnreadable, published[1].Reason);
        Assert.AreEqual(2, logs.NotesOutsideExchanges.Count);
        Assert.Contains("an unreadable peer", logs.NotesOutsideExchanges.Last());
        await stop.CancelAsync();
        Assert.AreEqual(SurlExitCode.Ok, await serving.WaitAsync(TestContext.CancellationToken));
    }

    [TestMethod]
    public async Task ServeAsync_ListenerReportsADroppedConnection_NotesItOutsideAnyExchange()
    {
        var factory = new FakeListenerFactory();
        var logs = new FakeExchangeLogFactory();
        var engine = new ServingEngine(
            factory, [new FakeConnectionProtocolServer("http")], logs, new ManualTimeProvider(), TimeSpan.Zero);
        using var stop = new CancellationTokenSource();
        var serving = engine.ServeAsync([Http], stop.Token);
        var report = await factory.ListenerFor(Http).WhenAskedToReportDrops.WaitAsync(TestContext.CancellationToken);

        report("Connection reset by peer (ConnectionReset)");

        CollectionAssert.AreEqual(
            new[] { "Dropped a connection on http://localhost:8080/ before an exchange opened: Connection reset by peer (ConnectionReset)" },
            logs.NotesOutsideExchanges);
        await stop.CancelAsync();
        Assert.AreEqual(SurlExitCode.Ok, await serving.WaitAsync(TestContext.CancellationToken));
    }
}
