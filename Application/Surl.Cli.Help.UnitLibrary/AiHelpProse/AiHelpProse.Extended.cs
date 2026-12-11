namespace Surl.Cli.Help;

internal static partial class AiHelpProse
{
    /// <summary>The <c>extended</c> topic's <c>About</c> paragraphs.</summary>
    private static IReadOnlyList<string> ExtendedAbout =>
    [
        "The extended protocol servers answer schemes the Curl port (https://github.com/StewartScottRogers/Curl) adds and upstream curl does not have. Each is judged by its protocol's specification and is not validated against upstream curl, unlike every other protocol topic's server.",
        "They are on unless the environment variable `SURL_EXTENSIONS` is `0`; unset, empty or any other value leaves them on. With `SURL_EXTENSIONS=0` no extended server is registered, and a listen URL naming an extended scheme writes `surl: (1) Protocol \"<scheme>\" not supported` and exits 1, as any scheme this build does not serve does. No command-line option turns them off.",
        "An extended scheme never changes how an original scheme is served, and has its own default port, which its topic's Schemes section lists. `surl --version` lists the extended schemes this build serves on an `Extended:` line after the `Protocols:` line; with none registered, or with `SURL_EXTENSIONS=0`, there is no such line.",
        "This build registers these extended protocol servers, the AMQP 0-9-1 broker for `amqp` and `amqps` (see the amqp topic), the AMQP 1.0 container for `amqp1` and `amqp1s` (see the amqp1 topic), the Azure Storage server for `az`, `abfs` and `abfss` (see the azure-storage topic), the CoAP server for `coap` and `coaps` (see the coap topic), the DNS server for `dns` (see the dns topic), the gRPC server for `grpc` and `grpcs` (see the grpc topic), the Google Cloud Storage server for `gs` (see the gs topic), the Kafka broker for `kafka` and `kafkas` (see the kafka topic), the MCP server for `mcp`, `mcps` and `mcp+stdio` (see the mcp topic), the MQTT 5.0 broker for `mqtt5`, `mqtt5s` and `mqtt5+ws` (see the mqtt5 topic) the NATS server for `nats` and `natss` (see the nats topic), the OCI registry server for `oci` (see the oci topic) the Redis server for `redis` and `rediss` (see the redis topic) the S3 server for `s3` (see the s3 topic) the SignalR server for `signalr` and `signalrs` (see the signalr topic) the Socket.IO server for `socketio` and `socketios` (see the socketio topic) the STOMP broker for `stomp` and `stomps` (see the stomp topic) the WebTransport server for `webtransport` (see the webtransport topic) and the XMPP server for `xmpp` and `xmpps` (see the xmpp topic); each one added gets its own topic.",
    ];
}
