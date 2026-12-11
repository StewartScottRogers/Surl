namespace Surl.Cli.Help;

internal static partial class AiHelpProse
{
    /// <summary>The <c>kafka</c> topic's <c>About</c> paragraphs.</summary>
    private static IReadOnlyList<string> KafkaAbout =>
    [
        "The Kafka broker answers the Apache Kafka wire protocol (ApiVersions, Metadata, SaslHandshake, SaslAuthenticate, Produce, Fetch, ListOffsets, InitProducerId, CreateTopics, the consumer-group requests and OffsetCommit, OffsetFetch) for `kafka` and `kafkas` listen URLs. It is an extended server (see the extended topic): it is judged by the Apache Kafka protocol guide (https://kafka.apache.org/protocol), not by upstream curl, which has no `kafka` scheme.",
        "Its topics are those of the one message bus the MQTT, NATS and STOMP servers also use, so a record produced over `kafka://` reaches a matching MQTT subscriber in the same run, and the reverse. Metadata advertises the address the client reached: the listener's own host and port (the port that bound, for a listen URL ending `:0`), or the connection's local address when the listener is bound to a wildcard address, so a client that reconnects to it reaches the same `surl`.",
        "Consumer groups are served in memory (FindCoordinator, JoinGroup, SyncGroup, Heartbeat, LeaveGroup, DescribeGroups, ListGroups) with committed offsets (OffsetCommit, OffsetFetch), CreateTopics and InitProducerId for idempotent producers: one group coordinator and one set of producer ids per `surl` instance, shared by `kafka` and `kafkas`. With `--topic-access`, a group is named `$group/<id>` and a caller needs `sub` on it to join, commit or read its offsets (refused with error 30, GROUP_AUTHORIZATION_FAILED).",
        "A login is needed unless `--allow-anonymous` is given: SASL `SCRAM-SHA-256` and `SCRAM-SHA-512` log in as an account (`--user`, `--user-file`) on `kafka`, and `PLAIN` as well on `kafkas`; `PLAIN` over `kafka` needs `--allow-plaintext-auth`, and `--auth` replaces this offer. A refused login closes the connection.",
        "`kafkas` is TLS from the first byte, so a `kafkas` listen URL needs `--cert`, `--self-signed` or TLS-SRP (see the tls topic). `kafka` defaults to port 9092 and `kafkas` to 9093. Fetch is served uncompressed unless `--kafka-fetch-compression <none|gzip|snappy|lz4|zstd>` (in any case, default `none`) names a codec: every record batch it serves is then compressed with it, and an unknown word is refused, exit 2.",
    ];
}
