using Surl.MessageBus;
using Surl.Protocol.Abstractions;

namespace Surl.Extended.Protocol.Amqp1.UnitTests;

/// <summary>
/// Every change an AMQP 1.0 client's frames make to the message bus names the exchange that made it
/// (ADR-0124 decision 1, BL-2997).
/// </summary>
public sealed partial class Amqp1ContainerConnectionTests
{
    [TestMethod]
    public async Task ServeAsync_APublishByEachRoute_RecordsItsBusChangesWithTheExchangeId()
    {
        var events = new RecordingSurlEventPublisher();
        var bus = new MessageBus.MessageBus(new ManualTimeProvider(), events: events);
        bus.Connect().DeclareQueue("orders", new BusQueueFlags(Durable: true));

        var changes = await BusChangesAsExchange7Async(
            bus,
            events,
            [
                .. TransactionFrames(Posted(1, 1), Control(0, 2, DischargeCommitHex)),
                BusFrame(new Amqp1Transfer(1) { DeliveryId = 3, DeliveryTag = [3], Settled = true }, Message),
                BusFrame(SenderAttach(2, "/topic/news")),
                BusFrame(new Amqp1Transfer(2) { DeliveryId = 4, DeliveryTag = [4], Settled = true }, Message),
            ]);

        AssertEveryChangeNamesExchange7(changes, StoreChange.Enqueued, StoreChange.Published);
        Assert.HasCount(2, changes.Where(change => change.Change == StoreChange.Enqueued).ToList());
    }

    [TestMethod]
    public async Task ServeAsync_ADeliveryFromAQueue_RecordsItsBusChangesWithTheExchangeId()
    {
        var events = new RecordingSurlEventPublisher();
        var bus = new MessageBus.MessageBus(new ManualTimeProvider(), events: events);
        Enqueue(bus, "orders", "one");

        var changes = await BusChangesAsExchange7Async(
            bus, events, Open(), Begin(), BusFrame(ReceiverAttach(0, "orders", senderSettleMode: 1)), BusFrame(Credit(0, deliveryCount: 0, credit: 5)));

        AssertEveryChangeNamesExchange7(changes, StoreChange.Delivered, StoreChange.Acknowledged);
    }

    [TestMethod]
    public async Task ServeAsync_ADurableSubscription_RecordsItsBusChangesWithTheExchangeId()
    {
        var events = new RecordingSurlEventPublisher();
        var bus = new MessageBus.MessageBus(new ManualTimeProvider(), events: events);

        var changes = await BusChangesAsExchange7Async(bus, events, Open(), Begin(), BusFrame(DurableAttach(0, "/topic/news", "never")));

        AssertEveryChangeNamesExchange7(changes, StoreChange.Written);
    }

    private async Task<List<StoreChangedEvent>> BusChangesAsExchange7Async(MessageBus.MessageBus bus, RecordingSurlEventPublisher events, params byte[][] frames)
    {
        var seededEventCount = events.Events.Count;
        var connection = new InMemoryConnection(frames.Select(frame => (ReadOnlyMemory<byte>)frame));
        var context = Context(new RecordingExchangeLog(), TestContext.CancellationToken) with { ExchangeId = 7 };

        await new Amqp1ContainerConnection(connection, context, Options(), bus, "alice").ServeAsync();

        return [.. events.Events.Skip(seededEventCount).OfType<StoreChangedEvent>().Where(change => change.Store == StoreKind.Bus)];
    }

    private static void AssertEveryChangeNamesExchange7(List<StoreChangedEvent> changes, params StoreChangeName[] kinds)
    {
        CollectionAssert.AreEquivalent(kinds, changes.Select(change => change.Change).Distinct().ToArray());
        var unnamed = changes.Where(change => change.ExchangeId != 7).Select(change => $"{change.Change} {change.Name} {change.ExchangeId}").ToArray();
        Assert.IsEmpty(unnamed, string.Join("; ", unnamed));
    }
}
