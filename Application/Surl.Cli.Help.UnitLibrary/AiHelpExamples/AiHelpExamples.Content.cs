using Surl.Protocol.Abstractions;

namespace Surl.Cli.Help;

public static partial class AiHelpExamples
{
    /// <summary>The examples of the <c>content</c> topic's examples, in ADR-0046 decision 7's order.</summary>
    private static AiHelpExample[] ContentExamples =>
    [
        Serving("content", "Serve in memory, with listings", ["--list-directories", HttpListenUrl], [ListeningOnHttp], [], ["curl http://127.0.0.1:<port>/"]),
        Serving("content", "Serve a data directory", ["--directory", "<path>", HttpListenUrl], [ListeningOnHttp], [], ["curl http://127.0.0.1:<port>/<file>"])
            with { Precondition = AiHelpExamplePrecondition.DataDirectoryExists },
        Serving("content", "Serve a folder as a read-only share", ["--share", "docs=<path>;readonly", HttpListenUrl], [ListeningOnHttp], [], ["curl http://127.0.0.1:<port>/docs/<file>"])
            with { Precondition = AiHelpExamplePrecondition.DirectoryExists },
        Refused(
            "content",
            "A data directory another surl holds",
            ["--directory", "<path>", HttpListenUrl],
            ["surl: (124) Directory <path> is in use by another surl process"],
            SurlExitCode.DataDirectoryInUse)
            with { Precondition = AiHelpExamplePrecondition.DataDirectoryHeldByAnotherSurl },
    ];
}
