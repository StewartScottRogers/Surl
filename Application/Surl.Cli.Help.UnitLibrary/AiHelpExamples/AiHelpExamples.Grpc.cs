using Surl.Protocol.Abstractions;

namespace Surl.Cli.Help;

public static partial class AiHelpExamples
{
    /// <summary>The examples of the <c>grpc</c> topic's examples, in ADR-0046 decision 7's order.</summary>
    private static AiHelpExample[] GrpcExamples =>
    [
        Serving(
            "grpc",
            "For a test: serve gRPC without accounts",
            ["--allow-anonymous", "grpc://127.0.0.1:0/"],
            ["Listening on grpc://127.0.0.1:<port>/"],
            ["surl: warning: --allow-anonymous: most requests and logins are accepted without checking credentials (see surl --help --allow-anonymous)"],
            [
                "curl --http2-prior-knowledge -H \"content-type: application/grpc-web+proto\" --data-binary @msg.bin http://127.0.0.1:<port>/surl.test.Echo/Echo",
                "curl --http1.1 -H \"content-type: application/grpc-web-text\" -d AAAAAAcKBWhlbGxv http://127.0.0.1:<port>/surl.test.Echo/Echo",
            ]),
    ];
}
