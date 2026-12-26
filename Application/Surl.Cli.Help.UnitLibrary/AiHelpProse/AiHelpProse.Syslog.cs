namespace Surl.Cli.Help;

internal static partial class AiHelpProse
{
    /// <summary>The <c>syslog</c> topic's <c>About</c> paragraphs.</summary>
    private static IReadOnlyList<string> SyslogAbout =>
    [
        "The syslog collector receives the messages a program logs, for `syslog` and `syslogs` listen URLs, so a test can check what was sent. It is an extended server (see the extended topic): it is judged by RFC 3164, 5424, 5425, 5426 and 6587, not by upstream curl, which has no `syslog` scheme. It never sends a byte to the sender.",
        "`syslog` is received over UDP and TCP on one port, 514 by default; `--syslog-transport <list>` takes `udp` and `tcp` (default `udp,tcp`), in any case, each once. `syslogs` is TLS over TCP from the first byte, 6514 by default, needs `--cert`, `--self-signed` or TLS-SRP (else exit 58) and is not changed by `--syslog-transport`; there is no DTLS.",
        "Nothing in syslog logs in. A `syslog` listen URL needs `--allow-anonymous`, or surl exits 2 with `surl: (2) syslog:// needs --allow-anonymous: nobody can log in over it`. A `syslogs` one needs `--cacert`, whose verified client certificate identifies the sender, or `--allow-anonymous`, or surl exits 2 with `surl: (2) syslogs:// needs --cacert or --allow-anonymous`.",
        "Each message is published, byte for byte and without its framing, to the one message bus every broker shares, on `syslog/<facility>/<severity>` such as `syslog/local0/error`, or `syslog/malformed` with the reason in the `syslog-malformed` header. A test subscribes over MQTT, AMQP, Kafka, NATS or STOMP (NATS writes the topic `syslog.local0.error`), or reads the topic's log through the control endpoint. A message is published with no account, so once `--topic-access` is given `syslog/#` needs `@everyone:pub`; a message the bus refuses is logged and dropped.",
        "A datagram is one message, and every datagram from one address and port is one exchange until `--idle-timeout` or `--max-time` ends it, so wait for the store change or the message, not for the exchange to end. Over TCP and TLS a frame starting with a digit `1` to `9` is counted (`<length> <message>`), one starting `<` ends at a line feed, and anything else is read to the next line feed and published to `syslog/malformed`.",
        "RFC 5424 (`<13>1 ...`) and BSD (RFC 3164) messages are both read, and `-v` writes one line per message with its fields. `--max-message` bounds a TCP or TLS frame (the connection is closed, nothing published), `--head-timeout` the handshake and first frame, `--idle-timeout` a silent sender, and `--max-filesize` the bus's message limit. `--fault` with `scheme=syslog` or `syslogs` takes `delay` and `drop`, at `accept` or for one message at the command stage (`command=message`, `path` its topic), and `out-of-space`; `error` and `refuse-login` are refused, exit 2.",
    ];
}
