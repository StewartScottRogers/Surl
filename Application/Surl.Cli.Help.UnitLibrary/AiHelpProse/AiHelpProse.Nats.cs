namespace Surl.Cli.Help;

internal static partial class AiHelpProse
{
    /// <summary>The <c>nats</c> topic's <c>About</c> paragraphs.</summary>
    private static IReadOnlyList<string> NatsAbout =>
    [
        "The NATS server answers the NATS client protocol (INFO, CONNECT, PUB, HPUB, SUB, UNSUB, MSG, HMSG, PING and PONG) for `nats` and `natss` listen URLs. It is an extended server (see the extended topic): it is judged by the NATS client protocol page (https://docs.nats.io/reference/reference-protocols/nats-protocol), not by upstream curl, which has no `nats` scheme.",
        "Its subjects, subscriptions and queue groups are those of the one message bus the MQTT server also uses, so a message published over `nats://` reaches a matching MQTT subscriber in the same run, and the reverse. A NATS client connects, sends CONNECT, then publishes with PUB or HPUB and subscribes with SUB; `*` and `>` match one and the rest of the tokens, and a queue group gives each message to one member.",
        "Every CONNECT needs a login unless `--allow-anonymous` is given: `user` and `pass` log in as that account (`--user`, `--user-file`), and `auth_token` as the account with an empty name whose password is the token. A refused login, an NKey or a JWT is answered `-ERR 'Authorization Violation'` and closed. A password over `nats://` is refused unchecked unless `--allow-plaintext-auth` is given (see the auth topic).",
        "`nats` never offers TLS. `natss` requires it before CONNECT, whether the client starts TLS at once or after the plain-text INFO that says `tls_required: true`, so a `natss` listen URL needs `--cert`, `--self-signed` or TLS-SRP (see the tls topic). Both schemes default to port 4222.",
        "CONNECT must arrive within `--head-timeout`, a line over `--max-line` and a payload over the smaller of `--max-message` and `--max-filesize` close the connection with `-ERR`, and the server sends its own PING every quarter of `--idle-timeout` and closes a client that leaves two unanswered.",
    ];
}
