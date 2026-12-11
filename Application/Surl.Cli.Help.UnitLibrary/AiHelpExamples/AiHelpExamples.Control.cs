using Surl.Protocol.Abstractions;

namespace Surl.Cli.Help;

public static partial class AiHelpExamples
{
    /// <summary>The examples of the <c>control</c> topic's examples, in ADR-0046 decision 7's order.</summary>
    private static AiHelpExample[] ControlExamples =>
    [
        Refused(
            "control",
            "A control endpoint that is not on loopback",
            ["--control", "http://0.0.0.0:0", "--control-token-file", "token.txt", HttpListenUrl],
            ["surl: (2) --control must listen on loopback (127.0.0.0/8, ::1 or localhost): http://0.0.0.0:0"],
            SurlExitCode.FailedInit),
    ];
}
