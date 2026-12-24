using Surl.MessageBus;
using Surl.Protocol.Abstractions;
using MessageBusStore = Surl.MessageBus.MessageBus;

namespace Surl.WebSocketSubprotocol.Stomp;

/// <summary>
/// Every bus change a STOMP session's frames make names the upgrade's exchange (ADR-0124 decision 1,
/// BL-3000). The harness's exchange is 7.
/// </summary>
[TestClass]
public sealed class StompExchangeNamingTests
{
    private readonly RecordingSurlEventPublisher busEvents = new();

    public TestContext TestContext { get; set; } = null!;

    [TestMethod]
    public async Task Send_ToATopicAndAQueue_PutsTheExchangeIdOnEveryBusChange()
    {
        var bus = new MessageBusStore(TimeProvider.System, events: busEvents);
        using var other = bus.Connect();
        other.Subscribe("t", _ => { });
        using var harness = new StompSessionHarness(bus: bus);
        await harness.ConnectAsync(TestContext.CancellationToken);
        var mark = busEvents.Events.Count;

        await harness.ReceiveAsync(StompSessionHarness.Frame("SEND", "destination:/topic/t", "x"), TestContext.CancellationToken);
        await harness.ReceiveAsync(StompSessionHarness.Frame("SEND", "destination:/queue/q", "y"), TestContext.CancellationToken);

        AssertChangesNameTheExchange(mark, StoreChange.Published, StoreChange.Delivered, StoreChange.Written, StoreChange.Enqueued);
    }

    [TestMethod]
    public async Task SubscribeAndAck_OfAQueue_PutTheExchangeIdOnTheDeliveryAndTheAcknowledgement()
    {
        var bus = new MessageBusStore(TimeProvider.System, events: busEvents);
        using var other = bus.Connect();
        other.DeclareQueue("q", new BusQueueFlags(Durable: true));
        bus.PublishToQueue("q", StompSessionHarness.Message("q", "one"));
        using var harness = new StompSessionHarness(bus: bus);
        await harness.ConnectAsync(TestContext.CancellationToken);
        var mark = busEvents.Events.Count;

        await harness.ReceiveFrameAsync("SUBSCRIBE", "id:s\ndestination:/queue/q\nack:client-individual", TestContext.CancellationToken);
        await harness.Sender.WaitForSentAsync(1, TestContext.CancellationToken);
        await harness.ReceiveFrameAsync("ACK", "id:2", TestContext.CancellationToken);

        AssertChangesNameTheExchange(mark, StoreChange.Delivered, StoreChange.Acknowledged);
    }

    private void AssertChangesNameTheExchange(int mark, params StoreChange[] expected)
    {
        var changes = busEvents.Events.Skip(mark).OfType<StoreChangedEvent>().ToArray();
        CollectionAssert.AreEquivalent(
            expected.Select(change => (StoreChangeName)change).ToArray(),
            changes.Select(change => change.Change).ToArray());
        CollectionAssert.AreEqual(
            Enumerable.Repeat((long?)7, changes.Length).ToArray(),
            changes.Select(change => change.ExchangeId).ToArray());
    }
}
