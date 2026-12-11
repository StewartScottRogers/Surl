using Surl.Protocol.Abstractions;

namespace Surl.Cli.Help;

public static partial class AiHelpExamples
{
    /// <summary>The examples of the <c>ftp</c> topic's examples, in ADR-0046 decision 7's order.</summary>
    private static AiHelpExample[] FtpExamples =>
    [
        Serving(
            "ftp",
            "For a test: serve FTP without accounts",
            ["--allow-anonymous", "ftp://127.0.0.1:0/"],
            ["Listening on ftp://127.0.0.1:<port>/"],
            ["surl: warning: --allow-anonymous: most requests and logins are accepted without checking credentials (see surl --help --allow-anonymous)"],
            ["curl ftp://127.0.0.1:<port>/example.txt"]),
    ];
}
