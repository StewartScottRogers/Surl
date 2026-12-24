using Surl.MessageBus;
using Surl.Protocol.Abstractions;
using Surl.WebSocket;
using MessageBusStore = Surl.MessageBus.MessageBus;

namespace Surl.WebSocketSubprotocol.Wamp;

/// <summary>
/// The <c>wamp.2.json</c> WebSocket subprotocol of the WAMP Basic Profile (wamp-proto.org), spoken by the broker end
/// (ADR-0225 decision 4; BL-2766).
/// </summary>
/// <remarks>
/// <para>
/// <c>HELLO</c> is answered <c>WELCOME</c> announcing the <c>broker</c> role, with a session id drawn from the seeded source.
/// <c>SUBSCRIBE</c> is answered <c>SUBSCRIBED</c>, and then each message published on the topic (a WAMP topic's dots become the
/// bus's levels, as an AMQP routing key's do) is an <c>EVENT</c>; <c>UNSUBSCRIBE</c> is answered <c>UNSUBSCRIBED</c>.
/// <c>PUBLISH</c> puts a message on the bus, and is answered <c>PUBLISHED</c> when it asks for acknowledgement. <c>GOODBYE</c> is
/// answered <c>GOODBYE</c>. <c>CALL</c>, <c>REGISTER</c> and <c>UNREGISTER</c> are answered <c>ERROR</c>: no dealer role is served.
/// Any other message, one malformed, or one before <c>HELLO</c> is answered <c>ABORT</c> <c>wamp.error.protocol_violation</c>
/// and the connection is closed.
/// </para>
/// </remarks>
public sealed class WampSubprotocol : IWebSocketSubprotocol
{
    /// <summary>The token the client offers and the <c>101</c> names.</summary>
    public const string SubprotocolName = "wamp.2.json";

    private readonly MessageBusStore bus;
    private readonly IIdentifierRandom random;

    /// <summary>
    /// Creates the subprotocol over the instance's shared message bus.
    /// </summary>
    /// <param name="bus">The bus whose topics a <c>SUBSCRIBE</c> reads and a <c>PUBLISH</c> writes.</param>
    /// <param name="random">The seeded source of session, subscription and publication ids.</param>
    /// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
    public WampSubprotocol(MessageBusStore bus, IIdentifierRandom random)
    {
        ArgumentNullException.ThrowIfNull(bus);
        ArgumentNullException.ThrowIfNull(random);
        this.bus = bus;
        this.random = random;
    }

    /// <inheritdoc />
    public string Name => SubprotocolName;

    /// <inheritdoc />
    public IWebSocketSubprotocolSession StartSession(WebSocketSubprotocolContext context)
    {
        ArgumentNullException.ThrowIfNull(context);

        return new WampSession(context, bus, bus.Connect(context.Account, new BusExchange(context.ExchangeId, context.ListenUrl, context.Scheme)), random);
    }
}
