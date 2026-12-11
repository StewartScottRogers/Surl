using Surl.Protocol.Abstractions;

namespace Surl.Cli.Help;

public static partial class AiHelpExamples
{
    /// <summary>The examples of the <c>pop3</c> topic's examples, in ADR-0046 decision 7's order.</summary>
    private static AiHelpExample[] Pop3Examples =>
    [
        Serving(
            "pop3",
            "For a test: retrieve mail without accounts",
            ["--allow-anonymous", "pop3://127.0.0.1:0/"],
            ["Listening on pop3://127.0.0.1:<port>/"],
            ["surl: warning: --allow-anonymous: most requests and logins are accepted without checking credentials (see surl --help --allow-anonymous)"],
            ["curl pop3://127.0.0.1:<port>/"]),
    ];
}
