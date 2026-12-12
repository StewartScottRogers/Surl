namespace Surl.Cli.Help;

internal static partial class AiHelpProse
{
    /// <summary>The <c>masque</c> topic's <c>About</c> paragraphs.</summary>
    private static IReadOnlyList<string> MasqueAbout =>
    [
        "The MASQUE proxy relays UDP and IP packets for HTTP/3 clients, for `masque` listen URLs, over QUIC and HTTP/3 on UDP. It is an extended server (see the extended topic): it is judged by its specification, not by upstream curl, which has no `masque` scheme and no option that sends CONNECT-UDP or CONNECT-IP. The specifications are RFC 9298 (CONNECT-UDP), RFC 9484 (CONNECT-IP), RFC 9297 (HTTP Datagrams and the Capsule Protocol), RFC 9220, RFC 9221 and RFC 9209 (`Proxy-Status`). The default port is 443. The Curl port's client may reach it as a live client in the `Integration` tests only; its output is never evidence.",
        "A client sends an extended `CONNECT` whose `:protocol` is `connect-udp` to `/.well-known/masque/udp/<host>/<port>/`, or `connect-ip` to `/.well-known/masque/ip/<target>/<ipproto>/` (both under the listen URL's path, if it has one), over `https`. The proxy answers `200` with `capsule-protocol: ?1` and relays one UDP flow per `connect-udp` request, or IPv4 packets per `connect-ip` request. A refusal has no body: `400` for a request or variable that does not parse, `404` for another path, `405` with `allow: CONNECT` for another method, and `403`, `502` or `504`, with a `proxy-status` header, for a destination the proxy will not or cannot reach.",
        "By default the proxy relays to loopback addresses only, and never to its own end point. `--proxy-allow-origin <address[/prefix]>` widens that as it does for the HTTP proxy and SOCKS (see the proxy topic); `--proxy-allow-origin '*'` admits every address and warns. A name that resolves outside the allowed ranges is refused. Each `CONNECT` is judged by the proxy's accounts (`--proxy-user`, `--proxy-user-file`) read from `Proxy-Authorization`: with an account a request without a login is refused `407`, and a wrong one `403`; with none there is no login.",
        "QUIC is always TLS 1.3, so a `masque` listen URL needs `--cert` or `--self-signed`, under TLS-SRP too (see the tls topic); ALPN offers `h3`. It binds UDP only, and `--idle-timeout` is the QUIC `max_idle_timeout`. No exception text, resolved address, account name or version reaches a peer.",
    ];
}
