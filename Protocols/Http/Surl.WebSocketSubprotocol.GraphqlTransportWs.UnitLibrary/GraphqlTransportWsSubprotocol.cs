using Surl.MessageBus;
using Surl.WebSocket;
using MessageBusStore = Surl.MessageBus.MessageBus;

namespace Surl.WebSocketSubprotocol.GraphqlTransportWs;

/// <summary>
/// The <c>graphql-transport-ws</c> WebSocket subprotocol of the graphql-ws library's <c>PROTOCOL.md</c>
/// (github.com/enisdenjo/graphql-ws), spoken by the server end (ADR-0225 decision 4; BL-2765).
/// </summary>
/// <remarks>
/// <para>
/// <c>connection_init</c> is answered <c>connection_ack</c>, <c>ping</c> <c>pong</c>. A <c>subscribe</c> names a bus topic by its
/// <c>operationName</c> (<c>graphql</c> when it has none). A <c>subscription</c> operation streams: each message later published on
/// the topic is one <c>next</c>, until the client sends <c>complete</c>. A <c>query</c> or <c>mutation</c> is a single-result
/// operation: the topic's retained message, if any, is its one <c>next</c>, then <c>complete</c>. A published message that is not a
/// JSON object is answered <c>error</c> and ends that operation. Fatal violations close the socket with <c>4400</c>, <c>4401</c>,
/// <c>4408</c>, <c>4409</c> or <c>4429</c>.
/// </para>
/// </remarks>
public sealed class GraphqlTransportWsSubprotocol : IWebSocketSubprotocol
{
    /// <summary>The token the client offers and the <c>101</c> names.</summary>
    public const string SubprotocolName = "graphql-transport-ws";

    /// <summary>
    /// How long a connection may wait before its <c>connection_init</c> (ADR-0225 decision 4), on the injected clock, when no other is given.
    /// </summary>
    public static readonly TimeSpan DefaultConnectionInitWaitTimeout = TimeSpan.FromSeconds(5);

    private readonly MessageBusStore bus;
    private readonly TimeSpan connectionInitWaitTimeout;

    /// <summary>
    /// Creates the subprotocol over the instance's shared message bus.
    /// </summary>
    /// <param name="bus">The bus whose topics a <c>subscribe</c> reads.</param>
    /// <param name="connectionInitWaitTimeout">The wait for <c>connection_init</c>; <see cref="DefaultConnectionInitWaitTimeout"/> when <see langword="null"/>.</param>
    /// <exception cref="ArgumentNullException"><paramref name="bus"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="connectionInitWaitTimeout"/> is not positive.</exception>
    public GraphqlTransportWsSubprotocol(MessageBusStore bus, TimeSpan? connectionInitWaitTimeout = null)
    {
        ArgumentNullException.ThrowIfNull(bus);
        var wait = connectionInitWaitTimeout ?? DefaultConnectionInitWaitTimeout;
        ArgumentOutOfRangeException.ThrowIfLessThanOrEqual(wait, TimeSpan.Zero);
        this.bus = bus;
        this.connectionInitWaitTimeout = wait;
    }

    /// <inheritdoc />
    public string Name => SubprotocolName;

    /// <inheritdoc />
    public IWebSocketSubprotocolSession StartSession(WebSocketSubprotocolContext context)
    {
        ArgumentNullException.ThrowIfNull(context);

        return new GraphqlTransportWsSession(context, bus.Connect(context.Account, new BusExchange(context.ExchangeId, context.ListenUrl, context.Scheme)), connectionInitWaitTimeout);
    }
}
