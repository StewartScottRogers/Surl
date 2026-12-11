namespace Surl.Cli.Help;

internal static partial class AiHelpProse
{
    /// <summary>The <c>mqtt5</c> topic's <c>About</c> paragraphs.</summary>
    private static IReadOnlyList<string> Mqtt5About =>
    [
        "The MQTT 5.0 broker answers `mqtt5` (TCP), `mqtt5s` (TLS from the first byte) and `mqtt5+ws` (MQTT over WebSocket, path `/mqtt`, subprotocol `mqtt`) listen URLs. It is an extended server (see the extended topic): it is judged by the MQTT Version 5.0 specification (https://docs.oasis-open.org/mqtt/mqtt/v5.0/mqtt-v5.0.html), not by upstream curl, which has no `mqtt5` scheme. `mqtt` stays the MQTT 3.1.1 server and is unchanged.",
        "It shares the one message bus the `mqtt`, NATS, STOMP, AMQP and Kafka servers use, so a message retained over `mqtt://` is delivered to an `mqtt5://` subscriber in the same run, and the reverse; retained messages persist where the bus does (`<path>/.surl/bus/` with `--directory`). Only session state is the broker's.",
        "Every CONNECT needs a login unless `--allow-anonymous` is given (see the auth topic). `mqtt5s` needs `--cert`, `--self-signed` or TLS-SRP (see the tls topic). `mqtt5` defaults to port 1883, `mqtt5s` to 8883 and `mqtt5+ws` to 80.",
        "A CONNECT logs in with its user name and password, or by MQTT 5.0 enhanced authentication (section 4.12): an Authentication Method of `SCRAM-SHA-256` or `SCRAM-SHA-1` logs in as an account (`--user`, `--user-file`) when `--auth` names `scram-sha-256` or `scram-sha-1`, with no password sent, so it needs neither TLS nor `--allow-plaintext-auth`. Without such an `--auth`, and for every other method, the CONNECT is answered CONNACK `0x8C` Bad authentication method. `--auth` replaces the accepted set of every server (see the auth topic), and a client may re-authenticate with AUTH `0x19` as the same account.",
        "A broker never ends a connection by itself, so a client that subscribes, prints what arrives and stops when the server disconnects (as upstream curl's one-shot `mqtt` read does) waits forever. `--mqtt5-disconnect-after-retained` (off by default; `--no-mqtt5-disconnect-after-retained` turns it off) makes the broker answer a SUBSCRIBE with SUBACK and the retained messages it releases, then send DISCONNECT `0x00` and close, discarding the client's Will as a normal end. Publishing is unaffected, but the listener is of no use as a broker for any other client, so use it only for a one-shot reader.",
    ];
}
