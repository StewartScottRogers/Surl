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
        Serving(
            "compression",
            "A dictionary for documents only, which the client may keep for an hour",
            [
                "--directory",
                "<path>",
                "--compression-dictionary",
                "/site.dict;match=/pages/*;match-dest=document;id=v1",
                "--add-header",
                "/site.dict=Cache-Control: max-age=3600",
                HttpListenUrl,
            ],
            [ListeningOnHttp],
            [],
            ["curl -D - -o site.dict http://127.0.0.1:<port>/site.dict"])
            with { Precondition = AiHelpExamplePrecondition.DataDirectoryExists },
        Serving(
            "compression",
            "For a test: add a dictionary at start and ask what each answer used",
            ["--directory", "<path>", "--seed", "compression_dictionaries:add_dictionary;path=/site.dict;match=/pages/*", HttpListenUrl],
            [ListeningOnHttp],
            [],
            ["curl -H \"Available-Dictionary: :<base64 sha-256>:\" -H \"Accept-Encoding: dcz\" -o page.dcz http://127.0.0.1:<port>/pages/a.html"])
            with { Precondition = AiHelpExamplePrecondition.DataDirectoryExists },
        Refused(
            "compression",
            "A key the option does not have",
            ["--compression-dictionary", "/site.dict;type=raw", HttpListenUrl],
            ["surl: option --compression-dictionary: the keys are match, match-dest and id", "surl: " + CommandLineFailure.TryHelpLine],
            SurlExitCode.FailedInit),
    ];
}
