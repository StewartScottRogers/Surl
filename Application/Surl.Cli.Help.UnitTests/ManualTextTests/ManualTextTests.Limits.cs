namespace Surl.Cli.Help;

public sealed partial class ManualTextTests
{
    private static string[] LimitsSectionLines =>
    [
        "LIMITS",
        "",
        "    Each limit is 0 for no limit:",
        "",
        "    - --max-connections <number>: connections at once, all listeners together;",
        "      default 1024.",
        "    - --max-connections-per-address <number>: connections at once from one",
        "      address; default 100.",
        "    - --idle-timeout <seconds>: an exchange idle this long is closed; default",
        "      120. A QUIC connection is kept for at least three probe timeouts.",
        "    - -m, --max-time <seconds>: the longest one exchange may take; default",
        "      3600.",
        "    - --head-timeout <seconds>: the time a client has to send a request head,",
        "      command line or first packet; default 30. One clock starts on a",
        "      connection when surl begins to serve it, after any accept-stage delay",
        "      fault, and covers an implicit-TLS handshake and the first head; each",
        "      later head gets all of it. The handshake after STARTTLS, STLS, AUTH TLS",
        "      or StartTLS, and",
        "      on a protected FTP data connection, has a head timeout of its own. QUIC,",
        "      HTTP/2 header blocks, DNS over TCP and TLS, SOCKS, DTLS and TELNET are",
        "      timed otherwise.",
        "    - --max-request-head <bytes>: the largest HTTP, RTSP or WebSocket",
        "      upgrade request head; default 100k.",
        "    - --max-line <bytes>: the longest command line; default 8192.",
        "    - --max-message <bytes>: the largest framed message, such as an MQTT",
        "      packet or a WebSocket message; default 1M.",
        "    - --max-filesize <bytes>: the largest upload; default 100M.",
        "",
        "    A size may end in k, M, G, T or P, each 1024 times the one before. A limit",
        "    reached ends only the connection or exchange that reached it, answered in",
        "    its protocol's own words where it has them; it never ends surl.",
        "",
        "    --shutdown-grace <seconds> is not a limit on a running server: it is how",
        "    long a stop waits for exchanges still open, such as a connection a client",
        "    keeps alive, before cancelling them; default 5. 0 cancels them at once,",
        "    which a test that is done with its server wants. A connection whose client",
        "    has not closed its side is waited for that long again, at most 2 seconds.",
        "",
    ];

    [TestMethod]
    public void Text_HasTheLimitsSectionWordForWord() =>
        StringAssert.Contains(ManualText.Text, string.Concat(LimitsSectionLines.Select(line => line + NewLine)));
}
