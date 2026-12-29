namespace Surl.Cli.Help;

internal static partial class AiHelpProse
{
    /// <summary>The <c>limits</c> topic's <c>About</c> paragraphs.</summary>
    private static IReadOnlyList<string> LimitsAbout =>
    [
        "Each limit is 0 for no limit:",
        "- `--max-connections <number>`: connections at once, all listeners together; default 1024.",
        "- `--max-connections-per-address <number>`: connections at once from one address; default 100.",
        "- `--idle-timeout <seconds>`: an exchange idle this long is closed, counting only silence the peer causes: while a `delay` fault holds the server the idle clock is stopped, so the wait never closes the connection; default 120. A QUIC connection (HTTP/3, WebTransport, MASQUE, DNS over QUIC) is never discarded as idle sooner than three probe timeouts, as RFC 9000 section 10.1 requires, so on a slow path it outlasts a short value.",
        "- `-m, --max-time <seconds>`: the longest one exchange may take; default 3600.",
        "- `--head-timeout <seconds>`: the time a client has to send a request head, command line or first packet; default 30. On a connection one clock starts when surl begins to serve it, after any `accept`-stage delay fault, and covers an implicit-TLS handshake and the first head, however the time is divided; each later head or command line gets the whole timeout from its first byte. The TLS handshake after `STARTTLS`, `STLS`, `AUTH TLS` or `StartTLS`, and on a protected FTP data connection, has a head timeout of its own. Timed otherwise: QUIC (the handshake, then each HTTP/3 request stream's headers), HTTP/2 (the clock ends with the preface; each header block has its own), DNS over TCP and TLS (each message), SOCKS (from the first byte), DTLS (the handshake alone) and TELNET (none).",
        "- `--max-request-head <bytes>`: the largest HTTP request head; default 100k.",
        "- `--max-line <bytes>`: the longest command line; default 8192.",
        "- `--max-message <bytes>`: the largest framed message, such as an MQTT packet; default 1M.",
        "- `--max-filesize <bytes>`: the largest upload; default 100M.",
        "A size may end in k, M, G, T or P, each 1024 times the one before. A limit reached ends only the connection or exchange that reached it, answered in its protocol's own words where it has them; it never ends surl.",
        "`--shutdown-grace <seconds>` is not a limit on a running server: it is how long a stop waits for exchanges still open, such as a connection a client keeps alive, before cancelling them; default 5, up to 2147483.647. 0 cancels them at once, which a test that is done with its server wants: a farewell that needs no wait (HTTP/2 `GOAWAY`, a QUIC `CONNECTION_CLOSE`) is still sent, and an exchange that already finished keeps its events and stored changes. A client that has not closed its side of the connection is then waited for no longer than the same period again, at most 2 seconds. An idle connection with no request in progress counts as open.",
    ];
}
