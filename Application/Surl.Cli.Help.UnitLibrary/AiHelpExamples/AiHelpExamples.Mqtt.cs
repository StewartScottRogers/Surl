using Surl.Protocol.Abstractions;

namespace Surl.Cli.Help;

public static partial class AiHelpExamples
{
    /// <summary>The examples of the <c>mqtt</c> topic's examples, in ADR-0046 decision 7's order.</summary>
    private static AiHelpExample[] MqttExamples =>
    [
        Serving(
            "mqtt",
            "For a test: serve MQTT without accounts",
            ["--allow-anonymous", "mqtt://127.0.0.1:0/"],
            ["Listening on mqtt://127.0.0.1:<port>/"],
            ["surl: warning: --allow-anonymous: most requests and logins are accepted without checking credentials (see surl --help --allow-anonymous)"],
            ["curl mqtt://127.0.0.1:<port>/example"]),
    ];
}
