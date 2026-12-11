using Surl.Protocol.Abstractions;

namespace Surl.Cli.Help;

public static partial class AiHelpExamples
{
    /// <summary>The examples of the <c>imap</c> topic's examples, in ADR-0046 decision 7's order.</summary>
    private static AiHelpExample[] ImapExamples =>
    [
        Serving(
            "imap",
            "For a test: read mail without accounts",
            ["--allow-anonymous", "imap://127.0.0.1:0/"],
            ["Listening on imap://127.0.0.1:<port>/"],
            ["surl: warning: --allow-anonymous: most requests and logins are accepted without checking credentials (see surl --help --allow-anonymous)"],
            ["curl imap://127.0.0.1:<port>/"]),
    ];
}
