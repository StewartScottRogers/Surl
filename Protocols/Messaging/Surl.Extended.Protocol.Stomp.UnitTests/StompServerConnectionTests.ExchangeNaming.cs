using Surl.MessageBus;
using Surl.Protocol.Abstractions;

namespace Surl.Extended.Protocol.Stomp.UnitTests;

/// <summary>
/// Every bus change a STOMP client's frames make names the exchange whose request made it
/// (ADR-0124 decision 1, BL-2999): SEND, SUBSCRIBE, ACK, NACK, COMMIT and the connection's end.
/// </summary>
public sealed partial class StompServerConnectionTests
{
    private const long ActingExchange = 41;

    private readonly RecordingSurlEventPublisher busEvents = new();

    [TestMethod]
    public async Task Send_ToATopicWithASubscriberAndABoundQueue_PutsItsExchangeIdOnEveryBusChange()
    {
        var bus = NewRecordingBus();
        using var other = bus.Connect();
        other.DeclareQueue("q");
        other.BindQueue("q", "t");
        other.Subscribe("t", _ => { });
        var session = await StartNamedAsync(bus, ActingExchange);
        var mark = busEvents.Events.Count;

        await session.SendAndWaitForReceiptAsync("SEND\ndestination:/topic/t\nreceipt:p\n\nx\0", "p");

        AssertChangesName(ActingExchange, mark, StoreChange.Published, StoreChange.Enqueued, StoreChange.Delivered);
        await session.CloseAsync();
    }

    [TestMethod]
    public async Task Send_ToAQueue_PutsItsExchangeIdOnTheQueuesCreationAndEnqueue()
    {
        var bus = NewRecordingBus();
        var session = await StartNamedAsync(bus, ActingExchange);
        var mark = busEvents.Events.Count;

        await session.SendAndWaitForReceiptAsync("SEND\ndestination:/queue/q\nreceipt:p\n\nx\0", "p");

        AssertChangesName(ActingExchange, mark, StoreChange.Written, StoreChange.Enqueued);
        await session.CloseAsync();
    }

    [TestMethod]
    public async Task Subscribe_ToAQueueWithAutoAck_PutsItsExchangeIdOnTheDeliveryAndTheAcknowledgement()
    {
        var bus = NewRecordingBus();
        SeedQueue(bus, "one");
        var session = await StartNamedAsync(bus, ActingExchange);
        var mark = busEvents.Events.Count;

        session.Send("SUBSCRIBE\nid:s\ndestination:/queue/q\n\n\0");
        await session.WaitUntilAsync(() => BusChangesSince(mark).Length == 2);

        AssertChangesName(ActingExchange, mark, StoreChange.Delivered, StoreChange.Acknowledged);
        await session.CloseAsync();
    }

    [TestMethod]
    public async Task AckAndNack_PutTheirExchangeIdOnTheAcknowledgementAndTheRedelivery()
    {
        var bus = NewRecordingBus();
        SeedQueue(bus, "one", "two");
        var session = await StartNamedAsync(bus, ActingExchange);
        var mark = busEvents.Events.Count;
        await session.SendAndWaitForReceiptAsync("SUBSCRIBE\nid:s\ndestination:/queue/q\nack:client-individual\nreceipt:s\n\n\0", "s");
        await session.WaitForAsync("two\0");

        await session.SendAndWaitForReceiptAsync("ACK\nid:1\nreceipt:a\n\n\0", "a");
        await session.SendAndWaitForReceiptAsync("NACK\nid:2\nreceipt:n\n\n\0", "n");
        await session.WaitForAsync("message-id:3\n");

        AssertChangesName(ActingExchange, mark, StoreChange.Delivered, StoreChange.Delivered, StoreChange.Acknowledged, StoreChange.Delivered);
        await session.CloseAsync();
    }

    [TestMethod]
    public async Task Commit_PutsItsExchangeIdOnEveryChangeOfTheTransaction()
    {
        var bus = NewRecordingBus();
        SeedQueue(bus, "one");
        var session = await StartNamedAsync(bus, ActingExchange);
        await session.SendAndWaitForReceiptAsync("SUBSCRIBE\nid:s\ndestination:/queue/q\nack:client\nreceipt:s\n\n\0", "s");
        await session.WaitForAsync("one\0");
        var mark = busEvents.Events.Count;
        await session.SendAndWaitForReceiptAsync(
            "BEGIN\ntransaction:t\n\n\0SEND\ndestination:/queue/r\ntransaction:t\n\nx\0SEND\ndestination:/topic/t\ntransaction:t\n\ny\0ACK\nid:1\ntransaction:t\nreceipt:h\n\n\0", "h");
        Assert.IsEmpty(BusChangesSince(mark));

        await session.SendAndWaitForReceiptAsync("COMMIT\ntransaction:t\nreceipt:c\n\n\0", "c");

        AssertChangesName(ActingExchange, mark, StoreChange.Written, StoreChange.Enqueued, StoreChange.Published, StoreChange.Acknowledged);
        await session.CloseAsync();
    }

    [TestMethod]
    public async Task Close_WithAnUnacknowledgedMessage_PutsItsExchangeIdOnTheRedeliveryItCauses()
    {
        var bus = NewRecordingBus();
        SeedQueue(bus, "one");
        var holder = await StartNamedAsync(bus, ActingExchange);
        await holder.SendAndWaitForReceiptAsync("SUBSCRIBE\nid:s\ndestination:/queue/q\nack:client\nreceipt:s\n\n\0", "s");
        await holder.WaitForAsync("one\0");
        var next = await StartNamedAsync(bus, ActingExchange + 1);
        await next.SendAndWaitForReceiptAsync("SUBSCRIBE\nid:s\ndestination:/queue/q\nack:client\nreceipt:s\n\n\0", "s");
        var mark = busEvents.Events.Count;

        await holder.CloseAsync();
        await next.WaitForAsync("one\0");

        AssertChangesName(ActingExchange, mark, StoreChange.Delivered);
        await next.CloseAsync();
    }

    private Surl.MessageBus.MessageBus NewRecordingBus() => new(TimeProvider.System, events: busEvents);

    private Task<StompTestSession> StartNamedAsync(Surl.MessageBus.MessageBus bus, long exchangeId) =>
        StompTestSession.StartAsync(bus, events: busEvents, exchangeId: exchangeId);

    private static void SeedQueue(Surl.MessageBus.MessageBus bus, params string[] bodies)
    {
        using var seeding = bus.Connect();
        seeding.DeclareQueue("q", new BusQueueFlags(Durable: true));
        foreach (var body in bodies)
        {
            bus.PublishToQueue("q", new BusMessage("q", System.Text.Encoding.UTF8.GetBytes(body)));
        }
    }

    private StoreChangedEvent[] BusChangesSince(int mark) =>
        [.. busEvents.Events.Skip(mark).OfType<StoreChangedEvent>().Where(change => change.Store == StoreKind.Bus)];

    // The changes made since the mark, in any order, each naming the exchange.
    private void AssertChangesName(long exchangeId, int mark, params StoreChange[] expected)
    {
        var changes = BusChangesSince(mark);
        CollectionAssert.AreEquivalent(
            expected.Select(change => (StoreChangeName)change).ToArray(),
            changes.Select(change => change.Change).ToArray());
        CollectionAssert.AreEqual(
            Enumerable.Repeat((long?)exchangeId, changes.Length).ToArray(),
            changes.Select(change => change.ExchangeId).ToArray());
    }
}
