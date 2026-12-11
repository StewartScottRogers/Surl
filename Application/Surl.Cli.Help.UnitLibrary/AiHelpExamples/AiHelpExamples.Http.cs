using Surl.Protocol.Abstractions;

namespace Surl.Cli.Help;

public static partial class AiHelpExamples
{
    /// <summary>The examples of the <c>http</c> topic's examples, in ADR-0046 decision 7's order.</summary>
    private static AiHelpExample[] HttpExamples =>
    [
        Serving("http", "Serve HTTP", [HttpListenUrl], [ListeningOnHttp], [], ["curl -I http://127.0.0.1:<port>/"]),
        Serving(
            "http",
            "For a test: make every POST /orders answer 201",
            ["--allow-anonymous", "--seed", "routes:add_route;method=POST;path=/orders;status=201;body=created", HttpListenUrl],
            [ListeningOnHttp],
            ["surl: warning: --allow-anonymous: most requests and logins are accepted without checking credentials (see surl --help --allow-anonymous)"],
            ["curl -d x http://127.0.0.1:<port>/orders"]),
        Serving(
            "http",
            "For a test: set a session cookie on every reply",
            ["--set-cookie", "session=t1;Path=/;HttpOnly", HttpListenUrl],
            [ListeningOnHttp],
            [],
            ["curl -c jar.txt http://127.0.0.1:<port>/"]),
        Refused(
            "http",
            "HTTP/3 needs an https listen URL",
            ["--http3", HttpListenUrl],
            ["surl: option --http3: " + CommandLineParser.NeedsAnHttpsListenUrl, "surl: " + CommandLineFailure.TryHelpLine],
            SurlExitCode.FailedInit),
    ];
}
