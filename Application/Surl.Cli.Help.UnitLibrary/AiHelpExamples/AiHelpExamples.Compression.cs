using Surl.Protocol.Abstractions;

namespace Surl.Cli.Help;

public static partial class AiHelpExamples
{
    /// <summary>The examples of the <c>compression</c> topic's examples, in ADR-0046 decision 7's order.</summary>
    private static AiHelpExample[] CompressionExamples =>
    [
        Serving(
            "compression",
            "Serve a file as a compression dictionary",
            ["--directory", "<path>", "--compression-dictionary", "/site.dict;match=/pages/*;id=v1", HttpListenUrl],
            [ListeningOnHttp],
            [],
            ["curl -D - -o page.dcz -H \"Available-Dictionary: :<base64 sha-256>:\" -H \"Accept-Encoding: dcz\" http://127.0.0.1:<port>/pages/a.html"])
            with { Precondition = AiHelpExamplePrecondition.DataDirectoryExists },
        Refused(
            "compression",
            "A key the option does not have",
            ["--compression-dictionary", "/site.dict;type=raw", HttpListenUrl],
            ["surl: option --compression-dictionary: the keys are match, match-dest and id", "surl: " + CommandLineFailure.TryHelpLine],
            SurlExitCode.FailedInit),
    ];
}
