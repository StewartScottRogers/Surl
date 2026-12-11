using Surl.Protocol.Abstractions;

namespace Surl.Cli.Help;

public static partial class AiHelpExamples
{
    /// <summary>The examples of the <c>limits</c> topic's examples, in ADR-0046 decision 7's order.</summary>
    private static AiHelpExample[] LimitsExamples =>
    [
        Refused(
            "limits",
            "An argument the option refuses",
            ["--max-time", "abc", HttpListenUrl],
            ["surl: option --max-time: " + OptionArgumentReader.NotANumber, "surl: " + CommandLineFailure.TryHelpLine],
            SurlExitCode.FailedInit),
    ];
}
