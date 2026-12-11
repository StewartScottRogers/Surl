namespace Surl.Cli.Help;

internal static partial class AiHelpProse
{
    /// <summary>The <c>websocket</c> topic's <c>About</c> paragraphs.</summary>
    private static IReadOnlyList<string> WebsocketAbout =>
    [
        "The WebSocket server (RFC 6455) answers the HTTP/1.1 upgrade `GET` upstream curl sends for `ws://` and `wss://` URLs with `101 Switching Protocols`, then sends the file at the request path as one binary message, or a directory's listing as one text message when `--list-directories` is given, in frames of at most 65536 payload bytes, then an empty `CLOSE`. `curl ws://127.0.0.1:<port>/<file> -o <local file>` downloads `<file>` that way.",
        "An upgrade that is not one is refused as RFC 6455 says, and curl exits 22: a missing path `404 Not Found`, a method other than GET `405 Method Not Allowed`, a request with no `Upgrade: websocket` or a `Sec-WebSocket-Version` other than 13 `426 Upgrade Required`, and any other malformed upgrade `400 Bad Request`. No subprotocol or extension is ever selected.",
        "`--ws-echo` makes the server an echo server instead: the path is not looked up, surl sends nothing of its own, and every complete client message is sent back whole until the client closes. It is how a libcurl program driving `curl_ws_send` and `curl_ws_recv` gets answers.",
        "The upgrade is judged as an HTTP GET (see the auth topic): on a scheme that never had an account to log in to it needs no login; once the scheme has had one it needs one, even after the last is removed through `--control`, until a reset or restore returns a state in which it never had one. curl logs in with Basic (`curl -u`), Bearer (`curl --oauth2-bearer`) or AWS Signature Version 4 (`curl --aws-sigv4`), which it sends unasked. Basic and Bearer over `ws://` are refused unchecked unless `--allow-plaintext-auth` is given. curl does not answer a `401`, so Digest, NTLM and Negotiate, though offered, end with exit 22.",
        "Once upgraded, a `PING` is answered with a `PONG` and a client `CLOSE` with a `CLOSE` echoing its code. A client frame or message past `--max-message` is answered `CLOSE` 1009 and an invalid one 1002 or 1007, and an exchange past `--idle-timeout` or `--max-time` `CLOSE` 1001. The upgrade head is bounded by `--max-request-head` and `--head-timeout`, answered 431 and 408 as the HTTP server answers them.",
        "`wss` is the same server over TLS from the first byte, so a `wss` listen URL needs `--cert`, `--self-signed` or TLS-SRP (see the tls topic).",
    ];
}
