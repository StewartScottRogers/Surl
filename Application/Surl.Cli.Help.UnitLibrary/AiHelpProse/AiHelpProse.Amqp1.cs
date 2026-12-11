namespace Surl.Cli.Help;

internal static partial class AiHelpProse
{
    /// <summary>The <c>amqp1</c> topic's <c>About</c> paragraphs.</summary>
    private static IReadOnlyList<string> Amqp1About =>
    [
        "The AMQP 1.0 container answers OASIS AMQP 1.0 (the protocol header, SASL, `open`, sessions, links, transfers, flow and disposition) for `amqp1` and `amqp1s` listen URLs. It is an extended server (see the extended topic): it is judged by the OASIS AMQP 1.0 specification (https://docs.oasis-open.org/amqp/core/v1.0/amqp-core-complete-v1.0.pdf), not by upstream curl, which has no `amqp1` scheme.",
        "Its nodes are the topics and queues of the one message bus the MQTT and NATS servers also use, so a message sent over `amqp1://` reaches a matching MQTT or NATS subscriber in the same run, and the reverse. A link address `topic/<t>` is the topic `<t>`, `queue/<q>` the queue `<q>`, and any other name the queue of that name; a queue is created by the first link that names it, and a `dynamic` receiver gets a queue of its own that is deleted when the link detaches.",
        "Every connection logs in with SASL unless `--allow-anonymous` is given, which also lets a client send the plain AMQP header and offers the `ANONYMOUS` mechanism: the mechanisms are those `--auth` accepts for the accounts (`--user`, `--user-file`), and `PLAIN` over `amqp1://` is offered only with `--allow-plaintext-auth` (see the auth topic). A refused login is answered `sasl-outcome` with code 1 and closed.",
        "`amqp1s` is the same container over TLS from the first byte, so an `amqp1s` listen URL needs `--cert`, `--self-signed` or TLS-SRP (see the tls topic). On `amqp1` a client may ask for TLS with the TLS protocol header, which is answered, and the connection upgraded, with `--cert`, `--self-signed` or TLS-SRP; with none of them it is answered with the SASL protocol header and the connection is closed. `amqp1` defaults to port 5672 and `amqp1s` to 5671.",
        "The client's `open` must arrive within `--head-timeout`, and the container closes a connection that sends nothing for `--idle-timeout` with `amqp:resource-limit-exceeded`, advertising half of it as its own `idle-time-out`.",
    ];
}
