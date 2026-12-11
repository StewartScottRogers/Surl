using Surl.Protocol.Abstractions;

namespace Surl.Cli.Help;

public static partial class AiHelpExamples
{
    /// <summary>The examples of the <c>tftp</c> topic's examples, in ADR-0046 decision 7's order.</summary>
    private static AiHelpExample[] TftpExamples =>
    [
        Serving("tftp", "Serve TFTP", ["tftp://127.0.0.1:0/"], ["Listening on tftp://127.0.0.1:<port>/"], [], ["curl tftp://127.0.0.1:<port>/example.txt"]),
    ];
}
