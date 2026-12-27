using Surl.Protocol.Abstractions;

namespace Surl.Cli.Help;

/// <summary>
/// ADR-0046 decision 7's examples, in its order: each <c>surl</c> command line with every line it
/// writes, its exit code and the upstream curl 8.21.0 command line that reaches it.
/// </summary>
public static partial class AiHelpExamples
{
    /// <summary>The <see cref="AiHelpExample.Topic"/> of the overview's own example.</summary>
    public const string OverviewTopic = "overview";

    private const string HttpListenUrl = "http://127.0.0.1:0/";
    private const string ListeningOnHttp = "Listening on http://127.0.0.1:<port>/";

    private static readonly AiHelpExample[] Table =
    [
        ..OverviewExamples,
        ..ListenUrlsExamples,
        ..SurlExamples,
        ..ContentExamples,
        ..AuthExamples,
        ..MailExamples,
        ..MessagesExamples,
        ..ProxyExamples,
        ..TestingExamples,
        ..TlsExamples,
        ..LoggingExamples,
        ..LimitsExamples,
        ..CompressionExamples,
        ..AmqpExamples,
        ..Amqp1Examples,
        ..AzureStorageExamples,
        ..CoapExamples,
        ..DictExamples,
        ..DnsExamples,
        ..FtpExamples,
        ..GopherExamples,
        ..GrpcExamples,
        ..GsExamples,
        ..HttpExamples,
        ..ImapExamples,
        ..KafkaExamples,
        ..LdapExamples,
        ..MasqueExamples,
        ..McpExamples,
        ..MemcachedExamples,
        ..MqttExamples,
        ..Mqtt5Examples,
        ..NatsExamples,
        ..OciExamples,
        ..Pop3Examples,
        ..RedisExamples,
        ..RtspExamples,
        ..S3Examples,
        ..SmbExamples,
        ..SmtpExamples,
        ..SignalrExamples,
        ..SocketioExamples,
        ..SocksExamples,
        ..SshExamples,
        ..StompExamples,
        ..SyslogExamples,
        ..TelnetExamples,
        ..TftpExamples,
        ..WebsocketServeExamples,
        ..WebtransportExamples,
        ..WireguardExamples,
        ..WebsocketEchoExamples,
        ..WebsocketSubprotocolExamples,
        ..WebsocketExtendedConnectExamples,
        ..XmppExamples,
        ..ExtendedExamples,
        ..ControlExamples,
    ];

    /// <summary>Every example, in ADR-0046 decision 7's order.</summary>
    public static IReadOnlyList<AiHelpExample> All => Table;

    private static AiHelpExample Serving(
        string topic, string title, string[] arguments, string[] output, string[] error, string[] curlCommandLines) =>
        new(topic, title, AiHelpExamplePrecondition.None, arguments, output, error, SurlExitCode.Ok, ServesUntilStopped: true, curlCommandLines);

    private static AiHelpExample Refused(string topic, string title, string[] arguments, string[] error, SurlExitCode exitCode) =>
        new(topic, title, AiHelpExamplePrecondition.None, arguments, [], error, exitCode, ServesUntilStopped: false, []);
}
