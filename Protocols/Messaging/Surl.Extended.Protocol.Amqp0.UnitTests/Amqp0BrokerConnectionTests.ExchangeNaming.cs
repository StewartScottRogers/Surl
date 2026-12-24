using Surl.Protocol.Abstractions;
using static Surl.Extended.Protocol.Amqp0.UnitTests.Amqp0ChannelTestBytes;
using static Surl.Extended.Protocol.Amqp0.UnitTests.Amqp0TestBytes;

namespace Surl.Extended.Protocol.Amqp0.UnitTests;

/// <summary>
/// Every change an AMQP 0-9-1 client's methods make to the message bus names the exchange (in Surl's
/// sense, the connection served) that made it (ADR-0124 decision 1, BL-2997).
/// </summary>
public sealed partial class Amqp0BrokerConnectionTests
{
    [TestMethod]
    public async Task ServeAsync_APublishByEachRoute_RecordsItsBusChangesWithTheExchangeId()
    {
        var changes = await BusChangesAsExchange7Async(
            QueueDeclare(1, "q"),
            QueueBind(1, "q", "amq.topic", "a.b"),
            ExchangeDeclare(1, "d", "direct"),
            QueueBind(1, "q", "d", "k"),
            PublishText(1, string.Empty, "q", "default exchange"),
            PublishText(1, "d", "k", "declared exchange"),
            PublishText(1, "amq.topic", "a.b", "topic space"),
            TxSelect(1),
            PublishText(1, string.Empty, "q", "committed"),
            TxCommit(1));

        AssertEveryChangeNamesExchange7(changes, StoreChange.Written, StoreChange.Enqueued, StoreChange.Published);
        Assert.HasCount(4, changes.Where(change => change.Change == StoreChange.Enqueued).ToList());
    }

    [TestMethod]
    [DataRow("", "q", DisplayName = "To a queue")]
    [DataRow("amq.topic", "a.b", DisplayName = "On the topic space")]
    public async Task ServeAsync_AnImmediatePublishToAConsumer_RecordsItsBusChangesWithTheExchangeId(string exchange, string routingKey)
    {
        var changes = await BusChangesAsExchange7Async(
            QueueDeclare(1, "q"),
            QueueBind(1, "q", "amq.topic", "a.b"),
            Consume(1, "q", "c1"),
            PublishText(1, exchange, routingKey, "now", bits: 2));

        AssertEveryChangeNamesExchange7(
            changes,
            exchange.Length == 0
                ? [StoreChange.Written, StoreChange.Enqueued, StoreChange.Delivered]
                : [StoreChange.Written, StoreChange.Published, StoreChange.Enqueued, StoreChange.Delivered]);
    }

    [TestMethod]
    public async Task ServeAsync_SettlingPurgingAndDeleting_RecordTheirBusChangesWithTheExchangeId()
    {
        var changes = await BusChangesAsExchange7Async(
            QueueDeclare(1, "q"),
            PublishText(1, string.Empty, "q", "acknowledged"),
            PublishText(1, string.Empty, "q", "discarded"),
            PublishText(1, string.Empty, "q", "purged"),
            Get(1, "q"),
            Ack(1, 1),
            Get(1, "q"),
            Reject(1, 2, requeue: false),
            QueuePurge(1, "q"),
            PublishText(1, string.Empty, "q", "left unacknowledged"),
            Get(1, "q"),
            ChannelClose(1),
            ChannelOpen(1),
            QueueDelete(1, "q"));

        AssertEveryChangeNamesExchange7(
            changes, StoreChange.Written, StoreChange.Enqueued, StoreChange.Delivered, StoreChange.Acknowledged, StoreChange.Deleted);
    }

    private async Task<List<StoreChangedEvent>> BusChangesAsExchange7Async(params byte[][] chunks)
    {
        var events = new RecordingSurlEventPublisher();
        var broker = NewBroker(new MessageBus.MessageBus(new ManualTimeProvider(), events: events));
        byte[][] all = [ProtocolHeader, PlainStartOk, DefaultTuneOk, Open("/"), ChannelOpen(1), .. chunks, Close()];

        await broker.ServeAsync(new InMemoryConnection(all.Select(chunk => (ReadOnlyMemory<byte>)chunk)), Context(new RecordingExchangeLog()) with { ExchangeId = 7 });

        return [.. events.Events.OfType<StoreChangedEvent>().Where(change => change.Store == StoreKind.Bus)];
    }

    private static void AssertEveryChangeNamesExchange7(List<StoreChangedEvent> changes, params StoreChangeName[] kinds)
    {
        CollectionAssert.AreEquivalent(kinds, changes.Select(change => change.Change).Distinct().ToArray());
        var unnamed = changes.Where(change => change.ExchangeId != 7).Select(change => $"{change.Change} {change.Name} {change.ExchangeId}").ToArray();
        Assert.IsEmpty(unnamed, string.Join("; ", unnamed));
    }
}
