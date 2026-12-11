namespace Surl.Cli.Help;

internal static partial class AiHelpProse
{
    /// <summary>The <c>webtransport</c> topic's <c>About</c> paragraphs.</summary>
    private static IReadOnlyList<string> WebtransportAbout =>
    [
        "The WebTransport server answers WebTransport clients for `webtransport` listen URLs, over QUIC and HTTP/3 on UDP. It is an extended server (see the extended topic): it is judged by the WebTransport over HTTP/3 draft, draft-ietf-webtrans-http3-16 (the WTH3 draft), with RFC 9220, RFC 9297 and RFC 9221, not by upstream curl, which has no `webtransport` scheme. The default port is 443.",
        "A client opens a session with an extended `CONNECT` whose `:protocol` is `webtransport-h3`; every path accepts a session, because a listen URL has no path to name one, and every other request is answered `405`. The server echoes the streams and datagrams a session carries, applies WTH3 flow control, and ends a session with `WT_CLOSE_SESSION`.",
        "Each `CONNECT` login is judged by the accounts allowed on `webtransport` (`--user`, `--user-file`). A `CONNECT` without a login is refused `401` unless `--allow-anonymous` is given, whether or not an account exists.",
        "QUIC is always TLS 1.3, so a `webtransport` listen URL needs `--cert` or `--self-signed`, under TLS-SRP too (see the tls topic); ALPN offers `h3`. It binds UDP only, and `--idle-timeout` is the QUIC `max_idle_timeout`.",
    ];
}
