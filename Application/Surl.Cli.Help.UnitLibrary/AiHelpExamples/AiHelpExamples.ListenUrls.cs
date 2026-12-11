using Surl.Protocol.Abstractions;

namespace Surl.Cli.Help;

public static partial class AiHelpExamples
{
    /// <summary>The examples of the <c>listen-urls</c> topic's examples, in ADR-0046 decision 7's order.</summary>
    private static AiHelpExample[] ListenUrlsExamples =>
    [
        Serving(
            "listen-urls",
            "Serve two listen URLs",
            [HttpListenUrl, "tftp://127.0.0.1:0/"],
            [ListeningOnHttp, "Listening on tftp://127.0.0.1:<port>/"],
            [],
            []),
        Refused("listen-urls", "A scheme this build does not serve", ["rtmp://127.0.0.1:0/"], ["surl: (1) Protocol \"rtmp\" not supported"], SurlExitCode.UnsupportedProtocol),
    ];
}
