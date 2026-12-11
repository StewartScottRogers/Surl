using Surl.Protocol.Abstractions;

namespace Surl.Cli.Help;

public static partial class AiHelpExamples
{
    /// <summary>The examples of the <c>extended</c> topic's examples, in ADR-0046 decision 7's order.</summary>
    private static AiHelpExample[] ExtendedExamples =>
    [
        Refused(
            "extended",
            "A scheme no server in this build answers",
            ["nosuchscheme://127.0.0.1:0/"],
            ["surl: (1) Protocol \"nosuchscheme\" not supported"],
            SurlExitCode.UnsupportedProtocol),
    ];
}
