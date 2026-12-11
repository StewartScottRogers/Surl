using Surl.Protocol.Abstractions;

namespace Surl.Cli.Help;

public static partial class AiHelpExamples
{
    /// <summary>The examples of the <c>proxy</c> topic's examples, in ADR-0046 decision 7's order.</summary>
    private static AiHelpExample[] ProxyExamples =>
    [
        Serving(
            "proxy",
            "Serve an HTTP proxy",
            ["--proxy", "http://127.0.0.1:0/"],
            ["Listening on http://127.0.0.1:<port>/"],
            [],
            ["curl -x http://127.0.0.1:<port>/ http://127.0.0.1:<origin-port>/"]),
        Serving(
            "proxy",
            "Ask the proxy's clients to log in",
            ["--proxy", "http://127.0.0.1:0/", "-U", "alice:secret"],
            ["Listening on http://127.0.0.1:<port>/"],
            [],
            ["curl -x http://127.0.0.1:<port>/ -U alice:secret http://127.0.0.1:<origin-port>/"]),
    ];
}
