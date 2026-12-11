namespace Surl.Cli.Help;

internal static partial class AiHelpProse
{
    /// <summary>The <c>stomp</c> topic's <c>About</c> paragraphs.</summary>
    private static IReadOnlyList<string> StompAbout =>
    [
        "The STOMP broker answers STOMP 1.2 (CONNECT or STOMP, SEND, SUBSCRIBE, UNSUBSCRIBE, ACK, NACK, BEGIN, COMMIT, ABORT and DISCONNECT) for `stomp` and `stomps` listen URLs. It is an extended server (see the extended topic): it is judged by the STOMP 1.2 specification (https://stomp.github.io/stomp-specification-1.2.html), not by upstream curl, which has no `stomp` scheme.",
        "Its destinations are those of the one message bus the MQTT and NATS servers also use, so a message sent over `stomp://` reaches a matching MQTT subscriber in the same run, and the reverse. A `/topic/` subscription receives only what is sent while it is subscribed: a retained message is MQTT's alone and is never delivered to a STOMP subscriber, so a test that needs a message waiting for a later STOMP subscriber sends it to a `/queue/`, which keeps it.",
        "Every CONNECT needs a login unless `--allow-anonymous` is given: `login` and `passcode` log in as that account (`--user`, `--user-file`). A refused login is answered with an ERROR frame and closed. A password over `stomp://` is refused unchecked unless `--allow-plaintext-auth` is given (see the auth topic).",
        "`stomps` is TLS from the first byte, so a `stomps` listen URL needs `--cert`, `--self-signed` or TLS-SRP (see the tls topic). `stomp` defaults to port 61613 and `stomps` to 61614. The server proposes heart-beats from `--idle-timeout`. A `stomps` connection past `--max-connections` is closed without an ERROR frame.",
    ];
}
