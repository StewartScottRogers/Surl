using Surl.Cli;
using Surl.Protocol.Abstractions;
using Surl.WebSocket;
using Surl.WebSocketSubprotocol.GraphqlTransportWs;
using Surl.WebSocketSubprotocol.Stomp;
using Surl.WebSocketSubprotocol.Wamp;
using MessageBusStore = Surl.MessageBus.MessageBus;

namespace Surl.Composition;

/// <summary>
/// Composes <c>--ws-subprotocol</c> (ADR-0225 decision 3, BL-2768): the <see cref="WebSocketSubprotocolSet"/> the WebSocket server
/// speaks, each handler over the instance's one message bus and its seeded random. A new subprotocol is one row of
/// <see cref="Registrations"/>; nothing switches on a name.
/// </summary>
internal static class WebSocketSubprotocolComposition
{
    /// <summary>How each name <see cref="WebSocketSubprotocolOptionReader.Names"/> accepts is built.</summary>
    internal static readonly IReadOnlyDictionary<string, Func<MessageBusStore, IIdentifierRandom, IWebSocketSubprotocol>> Registrations =
        new Dictionary<string, Func<MessageBusStore, IIdentifierRandom, IWebSocketSubprotocol>>(StringComparer.Ordinal)
        {
            ["graphql-transport-ws"] = (bus, _) => new GraphqlTransportWsSubprotocol(bus),
            ["wamp.2.json"] = (bus, random) => new WampSubprotocol(bus, random),
            ["v12.stomp"] = (bus, random) => new StompSubprotocol(bus, random),
        };

    /// <summary>Builds the set of the chosen subprotocols.</summary>
    /// <param name="names">The names given, each a key of <see cref="Registrations"/>; empty serves none.</param>
    /// <param name="bus">The instance's shared message bus.</param>
    /// <param name="random">The instance's source of identifiers for the WebSocket server.</param>
    /// <returns>The set, with one subprotocol per name in the order given.</returns>
    internal static WebSocketSubprotocolSet Compose(IReadOnlyList<string> names, MessageBusStore bus, IIdentifierRandom random) =>
        new(names.Select(name => Registrations[name](bus, random)));
}
