using System.Text;
using Surl.MessageBus;
using Surl.Protocol.Abstractions;
using Surl.WebSocket;
using MessageBusStore = Surl.MessageBus.MessageBus;

namespace Surl.WebSocketSubprotocol.GraphqlTransportWs;

/// <summary>
/// One session of the subprotocol over a real in-memory bus, a manual clock and a recording sender, driven the way the exchange drives it.
/// </summary>
internal sealed class GraphqlSessionHarness : IDisposable
{
    public GraphqlSessionHarness(string? account = null, MessageBusConfiguration? configuration = null, int maxSubscriptions = MessageBusStore.DefaultMaxSubscriptionsPerConnection)
    {
        Bus = new MessageBusStore(TimeProvider.System, maxSubscriptionsPerConnection: maxSubscriptions, configuration: configuration);
        Session = StartSessionOn(Bus, account);
    }

    private int eventsBeforeAcknowledging;

    public MessageBusStore Bus { get; }

    public ManualClock Clock { get; } = new();

    public RecordingSender Sender { get; } = new();

    public RecordingSurlEventPublisher Events { get; } = new();

    public IWebSocketSubprotocolSession Session { get; }

    public static BusMessage Message(string topic, string payload, bool retain = false) =>
        new(topic, Encoding.UTF8.GetBytes(payload)) { Retain = retain };

    public Task ReceiveAsync(string text, CancellationToken cancellationToken) =>
        Session.ReceiveMessageAsync(new WebSocketMessage(WebSocketOpcode.Text, Encoding.UTF8.GetBytes(text)), cancellationToken);

    public async Task AcknowledgeAsync(CancellationToken cancellationToken)
    {
        await ReceiveAsync("""{"type":"connection_init"}""", cancellationToken);
        Sender.ForgetSent();
        eventsBeforeAcknowledging = Events.Events.Count;
    }

    // The events published since the connection was acknowledged, or all of them before.
    public IReadOnlyList<WebSocketSubprotocolEvent> SubprotocolEvents =>
        [.. Events.Events.Skip(eventsBeforeAcknowledging).OfType<WebSocketSubprotocolEvent>()];

    public void Dispose() => Session.Dispose();

    private IWebSocketSubprotocolSession StartSessionOn(MessageBusStore bus, string? account) =>
        new GraphqlTransportWsSubprotocol(bus).StartSession(
            new WebSocketSubprotocolContext(Clock, new RecordingExchangeLog(), Events, 7, "ws://127.0.0.1:80/", "ws", account, Sender));
}
