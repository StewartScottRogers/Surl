using Surl.Protocol.Abstractions;
using MessageBusStore = Surl.MessageBus.MessageBus;

namespace Surl.WebSocketSubprotocol.Wamp;

/// <summary>A WAMP <c>PUBLISH</c>'s bus changes name the upgrade's exchange (ADR-0124 decision 1, BL-3000).</summary>
[TestClass]
public sealed class WampExchangeNamingTests
{
    public TestContext TestContext { get; set; } = null!;

    [TestMethod]
    public async Task Publish_PutsTheExchangeIdOnEveryBusChange()
    {
        var events = new RecordingSurlEventPublisher();
        var bus = new MessageBusStore(TimeProvider.System, events: events);
        using var other = bus.Connect();
        other.DeclareQueue("q");
        other.BindQueue("q", "a/b");
        other.Subscribe("a/b", _ => { });
        using var harness = new WampSessionHarness(bus: bus);
        await harness.WelcomeAsync(TestContext.CancellationToken);
        var mark = events.Events.Count;

        await harness.ReceiveAsync("""[16,2,{},"a.b",["x"]]""", TestContext.CancellationToken);

        var changes = events.Events.Skip(mark).OfType<StoreChangedEvent>().ToArray();
        CollectionAssert.AreEquivalent(
            new StoreChangeName[] { StoreChange.Published, StoreChange.Enqueued, StoreChange.Delivered },
            changes.Select(change => change.Change).ToArray());
        CollectionAssert.AreEqual(new long?[] { 7, 7, 7 }, changes.Select(change => change.ExchangeId).ToArray());
    }
}
