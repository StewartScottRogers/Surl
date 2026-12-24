using Surl.MessageBus;
using Surl.Protocol.Abstractions;
using Surl.WebSocket;
using MessageBusStore = Surl.MessageBus.MessageBus;

namespace Surl.WebSocketSubprotocol.Stomp;

/// <summary>
/// The <c>v12.stomp</c> WebSocket subprotocol: STOMP 1.2 (stomp.github.io/stomp-specification-1.2.html), one frame to a WebSocket
/// text message, spoken by the server end (ADR-0225 decision 4; BL-2767).
/// </summary>
/// <remarks>
/// <para>
/// <c>CONNECT</c> or <c>STOMP</c> is answered <c>CONNECTED</c> (<c>version:1.2</c>, <c>heart-beat</c>, <c>session</c>).
/// <c>SUBSCRIBE</c> subscribes to the bus topic or consumes the bus queue its <c>/topic/</c> or <c>/queue/</c> destination names, as the <c>stomp://</c> server does (a queue message goes to one subscriber, <c>ACK</c> settles it, <c>NACK</c> requeues it), and each
/// message published there is a <c>MESSAGE</c>; <c>SEND</c> publishes. <c>UNSUBSCRIBE</c>, <c>ACK</c>, <c>NACK</c>, <c>BEGIN</c>,
/// <c>COMMIT</c>, <c>ABORT</c> and <c>DISCONNECT</c> are served, and a <c>receipt</c> header on any of them is answered
/// <c>RECEIPT</c>. A frame before <c>CONNECT</c> or a malformed one is answered <c>ERROR</c> and the connection is closed.
/// </para>
/// </remarks>
public sealed class StompSubprotocol : IWebSocketSubprotocol
{
    /// <summary>The token the client offers and the <c>101</c> names.</summary>
    public const string SubprotocolName = "v12.stomp";

    private readonly MessageBusStore bus;
    private readonly IIdentifierRandom random;
    private readonly long heartBeatMilliseconds;

    /// <summary>
    /// Creates the subprotocol over the instance's shared message bus.
    /// </summary>
    /// <param name="bus">The bus whose topics a <c>SUBSCRIBE</c> reads and a <c>SEND</c> writes.</param>
    /// <param name="random">The seeded source of session ids and message ids.</param>
    /// <param name="heartBeatMilliseconds">The interval the server offers for heart-beats in both directions, in milliseconds; 0, the default, offers none (<c>heart-beat:0,0</c>).</param>
    /// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="heartBeatMilliseconds"/> is negative.</exception>
    public StompSubprotocol(MessageBusStore bus, IIdentifierRandom random, long heartBeatMilliseconds = 0)
    {
        ArgumentNullException.ThrowIfNull(bus);
        ArgumentNullException.ThrowIfNull(random);
        ArgumentOutOfRangeException.ThrowIfNegative(heartBeatMilliseconds);
        this.bus = bus;
        this.random = random;
        this.heartBeatMilliseconds = heartBeatMilliseconds;
    }

    /// <inheritdoc />
    public string Name => SubprotocolName;

    /// <inheritdoc />
    public IWebSocketSubprotocolSession StartSession(WebSocketSubprotocolContext context)
    {
        ArgumentNullException.ThrowIfNull(context);

        return new StompSession(context, bus, bus.Connect(context.Account, new BusExchange(context.ExchangeId, context.ListenUrl, context.Scheme)), random, heartBeatMilliseconds);
    }
}
