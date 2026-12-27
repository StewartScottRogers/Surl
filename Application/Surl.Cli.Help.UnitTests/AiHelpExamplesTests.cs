using Surl.Protocol.Abstractions;

namespace Surl.Cli.Help;

/// <summary>ADR-0046 decision 7: the examples, and what the parser says of each command line.</summary>
[TestClass]
public sealed class AiHelpExamplesTests
{
    // The file AiHelpExamplePrecondition.ConfigFileExists names.
    // The extended schemes the nats and s3 topics' examples serve, as surl registers them (BL-528, BL-421).
    private static readonly string[] ExtendedSchemesServed = ["abfs", "abfss", "amqp", "amqp1", "amqp1s", "amqps", "az", "coap", "coaps", "dns", "grpc", "grpcs", "gs", "kafka", "kafkas", "masque", "mcp", "mcp+stdio", "mcps", "memcached", "memcacheds", "mqtt5", "mqtt5+ws", "mqtt5s", "nats", "natss", "oci", "redis", "rediss", "s3", "signalr", "signalrs", "socketio", "socketios", "stomp", "stomps", "syslog", "syslogs", "webtransport", "wireguard", "xmpp", "xmpps"];

    private static readonly FakeConfigFileSource ExampleConfigFiles = new(("surl.cfg", "url = http://127.0.0.1:0/\n"));

    [TestMethod]
    public void Examples_AreTheAdrsExamplesAndEachAddedSinceInItsOrder()
    {
        string[] topics =
        [
            "overview", "listen-urls", "listen-urls", "surl", "surl", "surl", "surl", "surl", "surl", "content", "content", "content", "content", "auth", "auth", "auth", "auth", "auth", "auth", "auth", "auth", "auth", "auth", "mail", "mail", "messages", "proxy", "proxy", "testing", "testing", "testing", "testing", "tls", "tls", "tls", "tls",
            "logging", "limits", "compression", "compression", "compression", "compression", "amqp", "amqp1", "azure-storage", "azure-storage", "coap", "dict", "dns", "dns", "dns", "ftp", "gopher", "grpc", "grpc", "gs", "gs", "http", "http", "http", "http", "http", "http", "http", "http", "http", "http", "http", "http", "http", "http", "http", "http", "http", "http", "http", "http", "http", "http", "http", "http", "imap", "kafka", "ldap", "masque", "masque", "masque", "mcp", "mcp", "memcached", "mqtt", "mqtt5", "nats", "oci", "oci", "pop3", "redis", "rtsp", "s3", "s3", "smb", "smtp", "signalr", "socketio", "socks", "socks", "ssh", "ssh", "ssh", "stomp", "syslog", "syslog", "syslog", "telnet", "telnet", "tftp",
            "websocket", "webtransport", "wireguard", "websocket", "websocket", "websocket", "xmpp", "xmpp", "extended", "control",
        ];

        CollectionAssert.AreEqual(topics, AiHelpExamples.All.Select(example => example.Topic).ToArray());
    }

    [TestMethod]
    public void Examples_ARefusedCommandLine_WritesWhatTheParserRefusesWith()
    {
        foreach (var example in AiHelpExamples.All)
        {
            var parsed = CommandLineParser.Parse(example.Arguments.ToArray(), ExtendedSchemesServed, ExampleConfigFiles);
            if (parsed.Outcome != CommandLineOutcome.Refused)
            {
                continue;
            }

            var failure = parsed.Failure!;
            string[] expected = failure.FollowedByTryHelpLine
                ? ["surl: " + failure.Message, "surl: " + CommandLineFailure.TryHelpLine]
                : ["surl: " + failure.Message];
            CollectionAssert.AreEqual(expected, example.Error.ToArray(), example.Title);
            Assert.AreEqual(failure.ExitCode, example.ExitCode, example.Title);
            Assert.IsEmpty(example.Output, example.Title);
        }
    }

    // A listen URL on the WireGuard peer's tunnel address binds inside the tunnel at the port it names, not at the socket factory's bound port (BL-2713).
    private static bool IsOnTheWireGuardTunnel(Surl.Cli.SurlCommandLine commandLine, Surl.Protocol.Abstractions.ListenUrl listenUrl) =>
        commandLine.ListenUrls.Any(url => url.Scheme == "wireguard") && listenUrl.Host == (commandLine.WireGuardAddress?.ToString() ?? "10.77.0.1");

    [TestMethod]
    public void Examples_AServingCommandLine_WritesOneListeningLinePerListenUrl()
    {
        const int boundPort = 49731;
        foreach (var example in AiHelpExamples.All.Where(example => example.ServesUntilStopped))
        {
            var parsed = CommandLineParser.Parse(example.Arguments.Select(argument => argument.Replace("<path>", "data", StringComparison.Ordinal)).ToArray(), ExtendedSchemesServed, ExampleConfigFiles);
            Assert.AreEqual(CommandLineOutcome.Serve, parsed.Outcome, example.Title);

            var commandLine = parsed.CommandLine!;
            var expected = commandLine.LogLevel == Surl.Output.LogLevel.None
                ? []
                : commandLine.ListenUrls.Concat(commandLine.ProxyListenUrls)
                    .Select(listenUrl => Surl.Output.ListenerStatusLine.Format(listenUrl.WithBoundPort(IsOnTheWireGuardTunnel(commandLine, listenUrl) ? listenUrl.Port : boundPort)).Replace(":49731/", ":<port>/", StringComparison.Ordinal))
                    .ToArray();
            if (expected.Length > 0 && commandLine.ControlListenUrl is { } controlListenUrl)
            {
                // The control listener's status line follows the Listening on lines (ControlComposition.FormatStatusLine).
                expected = [.. expected, "Control endpoint listening on " + Surl.Output.ListenerStatusLine.FormatBoundListenUrl(controlListenUrl.WithBoundPort(boundPort)).Replace(":49731/", ":<port>/", StringComparison.Ordinal)];
            }

            // An issuer with a key made at start names its key ID after the other status lines (BL-2750); the ID is not a function of this test.
            var keyIdLines = example.Output.Where(line => line.StartsWith("privacy pass issuer key id ", StringComparison.Ordinal)).ToArray();
            Assert.AreEqual(commandLine.PrivacyPassIssuer && commandLine.PrivacyPassKeyFile is null ? 1 : 0, keyIdLines.Length, example.Title);
            // A WireGuard peer with a key made at start names its public key after the other status lines (BL-2713).
            var publicKeyLines = example.Output.Where(line => line.StartsWith("wireguard public key: ", StringComparison.Ordinal)).ToArray();
            Assert.AreEqual(commandLine.ListenUrls.Any(listenUrl => listenUrl.Scheme == "wireguard") && commandLine.WireGuardPrivateKeyFile is null ? 1 : 0, publicKeyLines.Length, example.Title);
            CollectionAssert.AreEqual(expected, example.Output.Except(keyIdLines).Except(publicKeyLines).ToArray(), example.Title);
            Assert.AreEqual(SurlExitCode.Ok, example.ExitCode, example.Title);
        }
    }
}
