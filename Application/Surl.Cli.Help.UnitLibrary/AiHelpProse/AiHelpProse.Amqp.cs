namespace Surl.Cli.Help;

internal static partial class AiHelpProse
{
    /// <summary>The <c>amqp</c> topic's <c>About</c> paragraphs.</summary>
    private static IReadOnlyList<string> AmqpAbout =>
    [
        "The AMQP broker answers AMQP 0-9-1 (connections, channels, exchanges, queues and the basic class, with publisher confirms and transactions) for `amqp` and `amqps` listen URLs, serving the one virtual host `/`. It is an extended server (see the extended topic): it is judged by the AMQP 0-9-1 specification (https://www.rabbitmq.com/resources/specs/amqp0-9-1.pdf), not by upstream curl, which has no `amqp` scheme.",
        "Its queues and topic exchange `amq.topic` are those of the one message bus the MQTT, NATS and STOMP servers also use, so a message published over `amqp://` reaches a matching MQTT subscriber in the same run, and the reverse.",
        "Every connection needs a login unless `--allow-anonymous` is given: with an account (`--user`, `--user-file`). By default `amqp://` offers CRAM-MD5, which sends no password and so needs no TLS; PLAIN and AMQPLAIN are offered only over TLS or with `--allow-plaintext-auth`, and `--auth` changes the set (see the auth topic). `--allow-anonymous` offers PLAIN, AMQPLAIN and ANONYMOUS on every transport, and the credentials are not checked. A refused login is answered `connection.close` 403 (see the auth topic).",
        "`amqps` is TLS from the first byte, so an `amqps` listen URL needs `--cert`, `--self-signed` or TLS-SRP (see the tls topic). `amqp` defaults to port 5672 and `amqps` to 5671. The broker offers heart-beats from `--idle-timeout`.",
    ];
}
