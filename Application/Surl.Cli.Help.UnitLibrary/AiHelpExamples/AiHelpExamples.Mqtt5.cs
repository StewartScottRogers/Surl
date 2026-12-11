using Surl.Protocol.Abstractions;

namespace Surl.Cli.Help;

public static partial class AiHelpExamples
{
    /// <summary>The examples of the <c>mqtt5</c> topic's examples, in ADR-0046 decision 7's order.</summary>
    private static AiHelpExample[] Mqtt5Examples =>
    [
        Serving(
            "mqtt5",
            "For a test: serve an MQTT 5.0 broker without accounts",
            ["--allow-anonymous", "mqtt5://127.0.0.1:0/"],
            ["Listening on mqtt5://127.0.0.1:<port>/"],
            ["surl: warning: --allow-anonymous: most requests and logins are accepted without checking credentials (see surl --help --allow-anonymous)"],
            []),
    ];
}
