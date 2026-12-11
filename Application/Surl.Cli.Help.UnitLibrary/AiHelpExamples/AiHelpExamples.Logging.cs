using Surl.Protocol.Abstractions;

namespace Surl.Cli.Help;

public static partial class AiHelpExamples
{
    /// <summary>The examples of the <c>logging</c> topic's examples, in ADR-0046 decision 7's order.</summary>
    private static AiHelpExample[] LoggingExamples =>
    [
        Serving("logging", "Silent mode writes nothing", ["-s", HttpListenUrl], [], [], []),
    ];
}
