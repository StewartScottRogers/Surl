using Surl.Protocol.Abstractions;

namespace Surl.Cli.Help;

public static partial class AiHelpExamples
{
    /// <summary>The examples of the <c>amqp</c> topic's examples, in ADR-0046 decision 7's order.</summary>
    private static AiHelpExample[] AmqpExamples =>
    [
        Serving(
            "amqp",
            "For a test: serve an AMQP 0-9-1 broker without accounts",
            ["--allow-anonymous", "amqp://127.0.0.1:0/"],
            ["Listening on amqp://127.0.0.1:<port>/"],
            ["surl: warning: --allow-anonymous: most requests and logins are accepted without checking credentials (see surl --help --allow-anonymous)"],
            []),
    ];
}
