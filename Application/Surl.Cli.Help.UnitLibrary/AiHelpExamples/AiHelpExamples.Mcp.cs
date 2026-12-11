using Surl.Protocol.Abstractions;

namespace Surl.Cli.Help;

public static partial class AiHelpExamples
{
    /// <summary>The examples of the <c>mcp</c> topic's examples, in ADR-0046 decision 7's order.</summary>
    private static AiHelpExample[] McpExamples =>
    [
        Serving(
            "mcp",
            "For a test: serve MCP without accounts",
            ["--allow-anonymous", "mcp://127.0.0.1:0/"],
            ["Listening on mcp://127.0.0.1:<port>/"],
            ["surl: warning: --allow-anonymous: most requests and logins are accepted without checking credentials (see surl --help --allow-anonymous)"],
            []),
        Refused(
            "mcp",
            "mcp+stdio: serves standard input and output alone",
            ["mcp+stdio:", "mcp://127.0.0.1:0/"],
            ["surl: mcp+stdio: serves standard input and output and cannot be combined with another listen URL"],
            SurlExitCode.FailedInit),
    ];
}
