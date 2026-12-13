using Surl.Protocol.Abstractions;

namespace Surl.Cli.Help;

public static partial class AiHelpExamples
{
    /// <summary>The <c>websocket</c> topic's serving example, in ADR-0046 decision 7's order.</summary>
    private static AiHelpExample[] WebsocketServeExamples =>
    [
        Serving("websocket", "Serve WebSocket", ["ws://127.0.0.1:0/"], ["Listening on ws://127.0.0.1:<port>/"], [], ["curl ws://127.0.0.1:<port>/example.txt"]),
    ];

    /// <summary>The <c>websocket</c> topic's echo example, which ADR-0046 decision 7's order places after the webtransport example.</summary>
    private static AiHelpExample[] WebsocketEchoExamples =>
    [
        Serving("websocket", "Echo WebSocket messages", ["--ws-echo", "ws://127.0.0.1:0/"], ["Listening on ws://127.0.0.1:<port>/"], [], []),
    ];

    /// <summary>The <c>websocket</c> topic's subprotocol example, which follows its echo example.</summary>
    private static AiHelpExample[] WebsocketSubprotocolExamples =>
    [
        Serving("websocket", "Serve a WebSocket subprotocol", ["--ws-subprotocol", "graphql-transport-ws", "ws://127.0.0.1:0/"], ["Listening on ws://127.0.0.1:<port>/"], [], ["curl -H \"Sec-WebSocket-Protocol: graphql-transport-ws\" ws://127.0.0.1:<port>/"]),
    ];

    /// <summary>The <c>websocket</c> topic's extended CONNECT example, which follows its subprotocol example.</summary>
    private static AiHelpExample[] WebsocketExtendedConnectExamples =>
    [
        Serving(
            "websocket",
            "For a test: serve WebSocket over HTTP/2 extended CONNECT (RFC 8441), for a client that speaks it; upstream curl does not",
            ["--ws-extended-connect", "h2", "--ws-echo", "--self-signed", "wss://127.0.0.1:0/"],
            ["Listening on wss://127.0.0.1:<port>/"],
            ["surl: warning: --self-signed: serving a throwaway certificate; clients must skip verification (curl -k)"],
            []),
    ];
}
