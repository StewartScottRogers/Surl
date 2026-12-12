using Surl.Protocol.Abstractions;

namespace Surl.Cli.Help;

public static partial class AiHelpExamples
{
    /// <summary>The examples of the <c>masque</c> topic's examples, in ADR-0046 decision 7's order.</summary>
    private static AiHelpExample[] MasqueExamples =>
    [
        Serving(
            "masque",
            "For a test: serve the MASQUE proxy with a throwaway certificate, in front of an HTTP/3 server on loopback, with no accounts",
            ["--self-signed", "--http3", "https://127.0.0.1:0/", "masque://127.0.0.1:0/"],
            ["Listening on https://127.0.0.1:<port>/", "Listening on masque://127.0.0.1:<port>/"],
            ["surl: warning: --self-signed: serving a throwaway certificate; clients must skip verification (curl -k)"],
            []),
        Serving(
            "masque",
            "For a test: give the CONNECT-IP tunnel its own addresses, the proxy at 10.99.0.1 and the client at 10.99.0.2",
            ["--self-signed", "--masque-address", "10.99.0.1", "--masque-client-address", "10.99.0.2", "masque://127.0.0.1:0/"],
            ["Listening on masque://127.0.0.1:<port>/"],
            ["surl: warning: --self-signed: serving a throwaway certificate; clients must skip verification (curl -k)"],
            []),
        Refused(
            "masque",
            "A MASQUE option needs a masque listen URL",
            ["--masque-address", "10.99.0.1", HttpListenUrl],
            ["surl: " + MasqueOptionReader.NeedsAListenUrl],
            SurlExitCode.FailedInit),
    ];
}
