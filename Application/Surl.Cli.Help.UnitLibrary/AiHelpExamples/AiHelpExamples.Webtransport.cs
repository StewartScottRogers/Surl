using Surl.Protocol.Abstractions;

namespace Surl.Cli.Help;

public static partial class AiHelpExamples
{
    /// <summary>The examples of the <c>webtransport</c> topic's examples, in ADR-0046 decision 7's order.</summary>
    private static AiHelpExample[] WebtransportExamples =>
    [
        Serving(
            "webtransport",
            "For a test: serve WebTransport with a throwaway certificate and no accounts",
            ["--self-signed", "--allow-anonymous", "webtransport://127.0.0.1:0/"],
            ["Listening on webtransport://127.0.0.1:<port>/"],
            [
                "surl: warning: --allow-anonymous: most requests and logins are accepted without checking credentials (see surl --help --allow-anonymous)",
                "surl: warning: --self-signed: serving a throwaway certificate; clients must skip verification (curl -k)",
            ],
            []),
    ];
}
