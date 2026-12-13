using Surl.Cli;
using Surl.Http3;
using Surl.Protocol.Abstractions;
using Surl.Protocol.Ws;

namespace Surl.Composition;

/// <summary>
/// What <c>--ws-extended-connect</c> does beyond the <c>ws</c> server's own HTTP/2 flag (ADR-0227 decision 3, BL-2782): with <c>h2</c> each
/// <c>wss</c> listen URL offers ALPN <c>h2</c> then <c>http/1.1</c>; with <c>h3</c> the <c>--http3</c> <c>https</c> listener gets a
/// <see cref="WebSocketHttp3ExtendedConnectHandler"/> for each connection, over the content store, accounts and WebSocket settings
/// the <c>ws</c> listener uses. Without the option nothing is marked and nothing is registered.
/// </summary>
public static class WebSocketExtendedConnectComposition
{
    private const string Http2 = "h2";
    private const string Http3 = "h3";
    private const string WssScheme = "wss";

    /// <summary>Marks every <c>wss</c> listen URL to offer ALPN <c>h2</c> when <c>--ws-extended-connect h2</c> is given.</summary>
    /// <param name="commandLine">The parsed command line.</param>
    /// <returns>The command line with its <c>wss</c> listen URLs marked, or itself without the option.</returns>
    public static SurlCommandLine MarkWssListenUrlsToOfferHttp2(SurlCommandLine commandLine)
    {
        ArgumentNullException.ThrowIfNull(commandLine);
        return commandLine.WsExtendedConnect.Contains(Http2)
            ? commandLine with { ListenUrls = [.. commandLine.ListenUrls.Select(MarkWhenWss)] }
            : commandLine;
    }

    /// <summary>
    /// Makes the factory that gives each HTTP/3 connection its WebSocket handler, or <see langword="null"/> without
    /// <c>--ws-extended-connect h3</c>.
    /// </summary>
    /// <param name="services">The start's services: the content store, the message bus and the WebSocket settings.</param>
    /// <returns>The factory, or <see langword="null"/>.</returns>
    internal static Func<ExchangeContext, IHttpAuthenticationSession, IHttp3ExtendedConnectHandler>? ComposeHttp3HandlerFactory(
        ComposedProtocolServices services)
    {
        if (!services.WebSocketExtendedConnect.Contains(Http3))
        {
            return null;
        }

        var contentStore = services.GetStore<Surl.Content.ContentStore>();
        var subprotocols = WebSocketSubprotocolComposition.Compose(
            services.WebSocketSubprotocols, services.GetStore<MessageBus.MessageBus>(), services.IdentifiersForServer("ws"));

        return (context, session) => new WebSocketHttp3ExtendedConnectHandler(
            context, contentStore, session, services.EchoesWebSocketMessages, subprotocols, services.RequiresWebSocketSubprotocol);
    }

    private static ListenUrl MarkWhenWss(ListenUrl listenUrl) =>
        listenUrl.Scheme == WssScheme ? listenUrl with { OffersHttp2 = true } : listenUrl;
}
