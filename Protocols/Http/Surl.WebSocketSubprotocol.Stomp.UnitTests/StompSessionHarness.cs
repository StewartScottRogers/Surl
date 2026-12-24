using System.Buffers.Binary;
using System.Text;
using Surl.MessageBus;
using Surl.Protocol.Abstractions;
using Surl.WebSocket;
using MessageBusStore = Surl.MessageBus.MessageBus;

namespace Surl.WebSocketSubprotocol.Stomp;

/// <summary>
/// One session of the subprotocol over a real in-memory bus and a recording sender, driven the way the exchange drives it.
/// </summary>
internal sealed class StompSessionHarness : IDisposable
{
    public StompSessionHarness(
        string? account = null,
        MessageBusStore? bus = null,
        ulong firstRandom = 0,
        MessageBusConfiguration? configuration = null,
        int maxSubscriptions = MessageBusStore.DefaultMaxSubscriptionsPerConnection,
        long maxMessageBytes = MessageBusStore.DefaultMaxMessageBytes,
        long heartBeatMilliseconds = 0,
        RecordingExchangeLog? log = null)
    {
        Bus = bus ?? new MessageBusStore(TimeProvider.System, maxSubscriptionsPerConnection: maxSubscriptions, maxMessageBytes: maxMessageBytes, configuration: configuration);
        Session = new StompSubprotocol(Bus, Random = new CountingIdentifierRandom(firstRandom), heartBeatMilliseconds).StartSession(
            new WebSocketSubprotocolContext(Clock, log ?? new RecordingExchangeLog(), Events, 7, "ws://127.0.0.1:80/", "ws", account, Sender));
    }

    public MessageBusStore Bus { get; }

    public CountingIdentifierRandom Random { get; }

    public ManualClock Clock { get; } = new();

    public RecordingSender Sender { get; } = new();

    public RecordingSurlEventPublisher Events { get; } = new();

    public IWebSocketSubprotocolSession Session { get; }

    public IReadOnlyList<WebSocketSubprotocolEvent> SubprotocolEvents => [.. Events.Events.OfType<WebSocketSubprotocolEvent>()];

    // A frame as the text of one message: the command, the headers, an empty line, the body and a NUL.
    public static string Frame(string command, string headers = "", string body = "") =>
        command + "\n" + (headers.Length == 0 ? string.Empty : headers + "\n") + "\n" + body + "\0";

    public static BusMessage Message(string topic, string payload) => new(topic, Encoding.UTF8.GetBytes(payload));

    public Task ReceiveAsync(string text, CancellationToken cancellationToken) =>
        Session.ReceiveMessageAsync(new WebSocketMessage(WebSocketOpcode.Text, Encoding.UTF8.GetBytes(text)), cancellationToken);

    public Task ReceiveFrameAsync(string command, string headers, CancellationToken cancellationToken) =>
        ReceiveAsync(Frame(command, headers), cancellationToken);

    // Says CONNECT and forgets the CONNECTED (session id 1), so the next id this session draws is 2.
    public async Task ConnectAsync(CancellationToken cancellationToken, string extraHeaders = "")
    {
        await ReceiveAsync(Frame("CONNECT", "accept-version:1.2\nhost:stomp.example" + extraHeaders), cancellationToken);
        Sender.ForgetSent();
    }

    public void Dispose() => Session.Dispose();

    // As the exchange ends a session: disposed, then awaited until what its end changed is stored.
    public async Task EndAsync()
    {
        Session.Dispose();
        if (Session is IAsyncDisposable storesItsEnd)
        {
            await storesItsEnd.DisposeAsync();
        }
    }
}

/// <summary>
/// A test's <see cref="IIdentifierRandom"/>: each id drawn is the next number, so the ids are 1, 2, 3 ... from the first given.
/// </summary>
internal sealed class CountingIdentifierRandom(ulong first) : IIdentifierRandom
{
    private ulong next = first;

    // Run as the next id is drawn, which for a delivery is after the subscription was found live and before it is sent.
    public Action? BeforeNext { get; set; }

    public void NextBytes(Span<byte> destination)
    {
        BeforeNext?.Invoke();
        BinaryPrimitives.WriteUInt64LittleEndian(destination, next++);
    }
}
