using System.Collections.Frozen;

namespace Surl.Cli.Help;

/// <summary>
/// The hand-written paragraphs of <c>surl --aihelp</c> (ADR-0046 decision 6): the overview's
/// <c>About</c>, <c>Command line</c> and <c>Conventions</c> and each topic's <c>About</c>, one
/// line per paragraph or list item. Each statement is true of the code it describes, and says it
/// as <see cref="ManualText"/> does where both say the same thing; work that changes that code
/// updates the paragraph in the same change.
/// </summary>
internal static partial class AiHelpProse
{
    /// <summary>The overview's <c>About</c> paragraphs.</summary>
    public static IReadOnlyList<string> OverviewAbout { get; } =
    [
        "surl is the server-side mate of curl: for each request upstream curl makes, surl is the server that answers it. Where `curl [options] <url>` names what to fetch, `surl [options] <url>` names what to listen on.",
        "`surl --version` names the schemes this build serves. Each protocol has a topic below with its schemes, their default ports, its options and an upstream curl command line that reaches it.",
        "surl serves until it is stopped with Ctrl+C or SIGTERM, and then exits 0.",
        OverviewNuGetTool,
        OverviewHosts,
    ];

    /// <summary>
    /// The overview's paragraph giving the two commands that get <c>surl</c> from nuget.org: installing the
    /// <c>Surly.Surl.Console</c> .NET tool and running it with <c>dotnet dnx</c> (ADR-0191 decision 5).
    /// </summary>
    public const string OverviewNuGetTool =
        "Each surl release after 0.1.12 is published to nuget.org as the .NET tool `Surly.Surl.Console`, which needs the .NET 10 SDK: "
        + "`dotnet tool install -g Surly.Surl.Console --prerelease` installs the `surl` command, and "
        + "`dotnet dnx Surly.Surl.Console --prerelease -- <options> <url>` runs surl without that install, with surl's arguments after `--`. "
        + "`--prerelease` lets each command take a preview version.";

    /// <summary>
    /// The overview's paragraph pointing at the two other hosts of the same servers, <c>Surl.Api</c> and
    /// <c>Surl.Mcp</c>, and where their own help lives (ADR-0099 decision 9, ADR-0103 decision 6).
    /// </summary>
    public const string OverviewHosts =
        "The same servers start in-process from .NET through the `Surly.Surl.Api` package (namespace `Surl.Api`): `SurlServer.StartAsync` takes a "
        + "`SurlServerOptions`, whose properties are these options, and its help is the package README and XML documentation. "
        + "An MCP client starts them through `surl-mcp`, the `Surl.Mcp` executable, on standard input and output: its tools, "
        + "`start_server`, `list_servers`, `stop_server` and `get_exchanges` among them, describe themselves, and it serves "
        + "these pages as the `surl://aihelp` resources.";

    /// <summary>The overview's <c>Command line</c> paragraphs.</summary>
    public static IReadOnlyList<string> OverviewCommandLine { get; } =
    [
        "A command line is `surl [options] <url>...`, with at least one listen URL (see the listen-urls topic).",
        "Options and listen URLs may come in any order and are read left to right; the first error ends the reading, and nothing is served. After `--` every argument is a listen URL.",
        "A long option's argument is the next argument (`--max-time 30`) or follows an equals sign (`--max-time=30`).",
        "Short options may be bundled: `-vs` is `-v -s`. An option that takes an argument ends the bundle and takes the rest of it as its argument, so `-vm30` is `-v -m 30`; with nothing left, it takes the next argument.",
        "A flag whose Allowed values say `--no-<name> turns it off` is turned off with `--no-<name>`, such as `--no-verbose`.",
        "An option or argument the command line refuses writes `surl: option --<name>: <reason>` to stderr, then `surl: try 'surl --help' or 'surl --manual' for more information`, and exits 2.",
    ];

    /// <summary>The overview's <c>Conventions</c> paragraphs.</summary>
    public static IReadOnlyList<string> OverviewConventions { get; } =
    [
        "Every topic page has the same five sections, in this order: About, Schemes, Options, Exit codes and Examples. A section with nothing in it holds the one line `Nothing for this topic.`.",
        "In the option table, Option is how the option is written; Argument type and Allowed values say what its argument may be; Default is its value when it is not given (`not applicable` when it has none); Loosens security says `yes, for tests only` for an option that loosens a secure default and writes a warning, `yes, widens what a peer may do` for one that exposes more, and `no` otherwise; Categories names every topic that lists it; Description is its `surl --help` line.",
        "In the exit-code table, Code is the process exit code, Name its name in surl's source, Meaning when surl returns it, and What to do next the step that fixes it.",
        "In an example, `<port>` stands for the port surl bound and `<path>` for a directory; substitute them. An example that serves keeps serving until it is stopped with Ctrl+C or SIGTERM, and then exits 0.",
        "`surl --help`, `surl --manual`, `surl --version` and these pages are written to stdout at every log level, `-s` included.",
    ];

    /// <summary>Each topic's <c>About</c> paragraphs, by topic name.</summary>
    public static IReadOnlyDictionary<string, IReadOnlyList<string>> TopicAbout { get; } = new Dictionary<string, IReadOnlyList<string>>(StringComparer.Ordinal)
    {
        ["amqp1"] = Amqp1About,
        ["auth"] = AuthAbout,
        ["compression"] = CompressionAbout,
        ["content"] = ContentAbout,
        ["control"] = ControlAbout,
        ["amqp"] = AmqpAbout,
        ["azure-storage"] = AzureStorageAbout,
        ["coap"] = CoapAbout,
        ["dict"] = DictAbout,
        ["dns"] = DnsAbout,
        ["grpc"] = GrpcAbout,
        ["gs"] = GsAbout,
        ["extended"] = ExtendedAbout,
        ["exit-codes"] = ExitCodesAbout,
        ["ftp"] = FtpAbout,
        ["gopher"] = GopherAbout,
        ["http"] = HttpAbout,
        ["limits"] = LimitsAbout,
        ["listen-urls"] = ListenUrlsAbout,
        ["logging"] = LoggingAbout,
        ["mail"] = MailAbout,
        ["memcached"] = MemcachedAbout,
        ["masque"] = MasqueAbout,
        ["mqtt"] = MqttAbout,
        ["mqtt5"] = Mqtt5About,
        ["messages"] = MessagesAbout,
        ["mcp"] = McpAbout,
        ["nats"] = NatsAbout,
        ["oci"] = OciAbout,
        ["pop3"] = Pop3About,
        ["imap"] = ImapAbout,
        ["kafka"] = KafkaAbout,
        ["ldap"] = LdapAbout,
        ["proxy"] = ProxyAbout,
        ["redis"] = RedisAbout,
        ["rtsp"] = RtspAbout,
        ["s3"] = S3About,
        ["signalr"] = SignalrAbout,
        ["socketio"] = SocketioAbout,
        ["socks"] = SocksAbout,
        ["webtransport"] = WebtransportAbout,
        ["wireguard"] = WireguardAbout,
        ["xmpp"] = XmppAbout,
        ["security"] = SecurityAbout,
        ["smb"] = SmbAbout,
        ["smtp"] = SmtpAbout,
        ["ssh"] = SshAbout,
        ["stomp"] = StompAbout,
        ["surl"] = SurlAbout,
        ["syslog"] = SyslogAbout,
        ["telnet"] = TelnetAbout,
        ["testing"] = TestingAbout,
        ["tftp"] = TftpAbout,
        ["tls"] = TlsAbout,
        ["websocket"] = WebsocketAbout,
    }.ToFrozenDictionary(StringComparer.Ordinal);
}
