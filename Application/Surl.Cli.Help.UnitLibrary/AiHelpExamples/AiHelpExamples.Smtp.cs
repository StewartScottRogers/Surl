using Surl.Protocol.Abstractions;

namespace Surl.Cli.Help;

public static partial class AiHelpExamples
{
    /// <summary>The examples of the <c>smtp</c> topic's examples, in ADR-0046 decision 7's order.</summary>
    private static AiHelpExample[] SmtpExamples =>
    [
        Serving(
            "smtp",
            "For a test: receive mail without accounts",
            ["--allow-anonymous", "smtp://127.0.0.1:0/"],
            ["Listening on smtp://127.0.0.1:<port>/"],
            ["surl: warning: --allow-anonymous: most requests and logins are accepted without checking credentials (see surl --help --allow-anonymous)"],
            ["curl --mail-from a@example.com --mail-rcpt b@example.com -T mail.txt smtp://127.0.0.1:<port>/example.com"]),
    ];
}
