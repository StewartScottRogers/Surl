using Surl.Protocol.Abstractions;
using Surl.WebSocket;
using MessageBusStore = Surl.MessageBus.MessageBus;

namespace Surl.WebSocketSubprotocol.GraphqlTransportWs;

/// <summary>
/// The one bus change a <c>graphql-transport-ws</c> session makes - it publishes nothing, but a query
/// reads the topic's retained message, which drops an expired one - names the upgrade's exchange
/// (ADR-0124 decision 1, BL-3000).
/// </summary>
[TestClass]
public sealed class GraphqlTransportWsExchangeNamingTests
{
    public TestContext TestContext { get; set; } = null!;

    [TestMethod]
    public async Task Query_ThatDropsAnExpiredRetainedMessage_PutsTheExchangeIdOnTheBusChange()
    {
        var clock = new SettableClock();
        var events = new RecordingSurlEventPublisher();
        var bus = new MessageBusStore(clock, events: events);
        bus.Publish(GraphqlSessionHarness.Message("graphql", """{"data":1}""", retain: true) with { ExpiresAt = clock.UtcNow.AddSeconds(1) });
        clock.UtcNow = clock.UtcNow.AddSeconds(2);
        using var session = new GraphqlTransportWsSubprotocol(bus).StartSession(
            new WebSocketSubprotocolContext(new ManualClock(), new RecordingExchangeLog(), events, 7, "ws://127.0.0.1:80/", "ws", null, new RecordingSender()));
        await ReceiveAsync(session, """{"type":"connection_init"}""");
        var mark = events.Events.Count;

        await ReceiveAsync(session, """{"id":"1","type":"subscribe","payload":{"query":"query { a }"}}""");

        var change = events.Events.Skip(mark).OfType<StoreChangedEvent>().Single();
        Assert.AreEqual((StoreChangeName)StoreChange.Deleted, change.Change);
        Assert.AreEqual(7L, change.ExchangeId);
    }

    private Task ReceiveAsync(IWebSocketSubprotocolSession session, string text) => session.ReceiveMessageAsync(
        new WebSocketMessage(WebSocketOpcode.Text, System.Text.Encoding.UTF8.GetBytes(text)),
        TestContext.CancellationToken);

    private sealed class SettableClock : TimeProvider
    {
        public DateTimeOffset UtcNow { get; set; } = new(2026, 1, 1, 0, 0, 0, TimeSpan.Zero);

        public override DateTimeOffset GetUtcNow() => UtcNow;
    }
}
