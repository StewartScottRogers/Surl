using System.Buffers.Binary;
using System.Text;
using Surl.MessageBus;
using Surl.Protocol.Abstractions;
using Surl.WebSocket;
using MessageBusStore = Surl.MessageBus.MessageBus;

namespace Surl.WebSocketSubprotocol.Wamp;

/// <summary>
/// One session of the subprotocol over a real in-memory bus and a recording sender, driven the way the exchange drives it.
/// </summary>
internal sealed class WampSessionHarness : IDisposable
{
    public WampSessionHarness(
        string? account = null,
        MessageBusStore? bus = null,
        ulong firstRandom = 0,
        MessageBusConfiguration? configuration = null,
        int maxSubscriptions = MessageBusStore.DefaultMaxSubscriptionsPerConnection,
        long maxMessageBytes = MessageBusStore.DefaultMaxMessageBytes,
        RecordingExchangeLog? log = null)
    {
        Bus = bus ?? new MessageBusStore(TimeProvider.System, maxSubscriptionsPerConnection: maxSubscriptions, maxMessageBytes: maxMessageBytes, configuration: configuration);
        Session = new WampSubprotocol(Bus, new CountingIdentifierRandom(firstRandom)).StartSession(
            new WebSocketSubprotocolContext(TimeProvider.System, log ?? new RecordingExchangeLog(), Events, 7, "ws://127.0.0.1:80/", "ws", account, Sender));
    }

    public MessageBusStore Bus { get; }

    public RecordingSender Sender { get; } = new();

    public RecordingSurlEventPublisher Events { get; } = new();

    public IWebSocketSubprotocolSession Session { get; }

    public IReadOnlyList<WebSocketSubprotocolEvent> SubprotocolEvents => [.. Events.Events.OfType<WebSocketSubprotocolEvent>()];

    public static BusMessage Message(string topic, string payload) => new(topic, Encoding.UTF8.GetBytes(payload));

    public Task ReceiveAsync(string text, CancellationToken cancellationToken) =>
        Session.ReceiveMessageAsync(new WebSocketMessage(WebSocketOpcode.Text, Encoding.UTF8.GetBytes(text)), cancellationToken);

    // Says HELLO and forgets the WELCOME (session id 1), so the next id this session draws is 2.
    public async Task WelcomeAsync(CancellationToken cancellationToken)
    {
        await ReceiveAsync("""[1,"somerealm",{"roles":{"publisher":{},"subscriber":{}}}]""", cancellationToken);
        Sender.ForgetSent();
    }

    public void Dispose() => Session.Dispose();
}

/// <summary>
/// A test's <see cref="IIdentifierRandom"/>: each id drawn is the next number, so the ids are 1, 2, 3 ... from the first given.
/// </summary>
internal sealed class CountingIdentifierRandom(ulong first) : IIdentifierRandom
{
    private ulong next = first;

    public void NextBytes(Span<byte> destination) => BinaryPrimitives.WriteUInt64LittleEndian(destination, next++);
}
