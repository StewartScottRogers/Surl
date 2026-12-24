using Surl.MessageBus;
using Surl.Protocol.Abstractions;
using static Surl.Extended.Protocol.Mqtt5.UnitTests.Mqtt5BrokerExchange;

namespace Surl.Extended.Protocol.Mqtt5.UnitTests;

/// <summary>
/// Every change an MQTT 5 client's requests make to the message bus names the exchange that made it
/// (ADR-0124 decision 1, BL-2996), a kept session's following the connection that takes it up.
/// </summary>
public sealed partial class Mqtt5BrokerTests
{
    private readonly ManualTimeProvider namingClock = new();
    private readonly RecordingSurlEventPublisher busEvents = new();
    private int seededBusEventCount;

    [TestMethod]
    public async Task ServeAsync_ARetainedPublish_RecordsItsBusChangesWithTheExchangeId()
    {
        var (broker, _) = NamingBroker();
        var publisher = await ConnectAsExchangeAsync(broker, 7, Connect("p"));

        publisher.Send(Publish("t", "a", 1, 1, retain: true));
        _ = await publisher.ReadPacketAsync();

        AssertBusChanges(7, StoreChange.Written, StoreChange.Published);
        Assert.IsEmpty(await publisher.DisconnectAsync());
    }

    [TestMethod]
    public async Task ServeAsync_ASubscribeReachingAnExpiredRetainedMessage_RecordsItsRemovalWithTheExchangeId()
    {
        var (broker, state) = NamingBroker();
        RetainThenExpire(state);
        var subscriber = await ConnectAsExchangeAsync(broker, 7, Connect("s"));

        await SubscribeAsync(subscriber, "t", 1);

        AssertBusChanges(7, StoreChange.Deleted);
        Assert.IsEmpty(await subscriber.DisconnectAsync());
    }

    [TestMethod]
    public async Task ServeAsync_AResumedSession_NamesTheExchangeThatTookItUpAndNoneWhileNoConnectionServesIt()
    {
        var (broker, state) = NamingBroker();
        var first = await ConnectAsExchangeAsync(broker, 1, Connect("s", properties: [SessionExpiry(60)]));
        Assert.IsEmpty(await first.DisconnectAsync());
        var kept = state.OpenSession("s", null, cleanStart: false, TimeSpan.FromSeconds(60), "mqtt5", out var wasKept)!;
        Assert.IsTrue(wasKept);
        Assert.IsNull(kept.BusConnection.Exchange);
        state.CloseSession(kept, namingClock);
        RetainThenExpire(state);

        var resumed = await ConnectAsExchangeAsync(broker, 2, Connect("s", properties: [SessionExpiry(60)], cleanStart: false));
        await SubscribeAsync(resumed, "t", 0);
        resumed.Send(Publish("u", "a", 0, 0), PingRequest);
        _ = await resumed.ReadPacketAsync();

        AssertBusChanges(2, StoreChange.Deleted, StoreChange.Published);
        Assert.IsEmpty(await resumed.DisconnectAsync());
        Assert.IsNull(kept.BusConnection.Exchange);
    }

    [TestMethod]
    [DataRow(0u, DisplayName = "Published as the connection ends")]
    [DataRow(5u, DisplayName = "Published after its delay")]
    public async Task ServeAsync_AWill_RecordsItsBusChangesWithItsClientsExchangeId(uint delaySeconds)
    {
        var (broker, _) = NamingBroker();
        var client = await ConnectAsExchangeAsync(broker, 7, Connect("w", properties: [SessionExpiry(60)], will: Will(WillDelay(delaySeconds))));

        client.Abort();
        await client.ServingEndedAsync();
        namingClock.Advance(TimeSpan.FromSeconds(delaySeconds));

        AssertBusChanges(7, StoreChange.Written, StoreChange.Published);
    }

    private (Mqtt5Broker Broker, Mqtt5BrokerState State) NamingBroker()
    {
        var state = new Mqtt5BrokerState(new Surl.MessageBus.MessageBus(namingClock, events: busEvents));
        return (Broker(state), state);
    }

    private Task<Mqtt5TestClient> ConnectAsExchangeAsync(Mqtt5Broker broker, long exchangeId, byte[] connect) =>
        Mqtt5TestClient.ConnectAsync(broker, Context(namingClock, TestContext.CancellationToken) with { ExchangeId = exchangeId }, connect);

    private void RetainThenExpire(Mqtt5BrokerState state)
    {
        state.Bus.Publish(new BusMessage("t", "hi"u8.ToArray()) { Retain = true, ExpiresAt = namingClock.GetUtcNow().AddSeconds(1) });
        namingClock.Advance(TimeSpan.FromSeconds(2));
        seededBusEventCount = busEvents.Events.Count;
    }

    private void AssertBusChanges(long exchangeId, params StoreChangeName[] expected)
    {
        var changes = busEvents.Events.Skip(seededBusEventCount).OfType<StoreChangedEvent>().ToList();
        CollectionAssert.AreEqual(expected, changes.Select(change => change.Change).ToArray());
        CollectionAssert.AreEqual(expected.Select(_ => (long?)exchangeId).ToArray(), changes.Select(change => change.ExchangeId).ToArray());
    }
}
