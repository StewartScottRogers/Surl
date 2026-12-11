using Surl.Protocol.Abstractions;

namespace Surl.Cli.Help;

public static partial class AiHelpExamples
{
    /// <summary>The examples of the overview's own example, in ADR-0046 decision 7's order.</summary>
    private static AiHelpExample[] OverviewExamples =>
    [
        Serving(OverviewTopic, "Serve HTTP on an ephemeral port", [HttpListenUrl], [ListeningOnHttp], [], ["curl http://127.0.0.1:<port>/"]),
    ];
}
