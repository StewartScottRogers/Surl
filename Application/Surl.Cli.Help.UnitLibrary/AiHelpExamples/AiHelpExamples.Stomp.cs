using Surl.Protocol.Abstractions;

namespace Surl.Cli.Help;

public static partial class AiHelpExamples
{
    /// <summary>The examples of the <c>stomp</c> topic's examples, in ADR-0046 decision 7's order.</summary>
    private static AiHelpExample[] StompExamples =>
    [
        Serving(
            "stomp",
            "For a test: serve a STOMP broker without accounts",
            ["--allow-anonymous", "stomp://127.0.0.1:0/"],
            ["Listening on stomp://127.0.0.1:<port>/"],
            ["surl: warning: --allow-anonymous: most requests and logins are accepted without checking credentials (see surl --help --allow-anonymous)"],
            []),
    ];
}
