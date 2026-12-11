using Surl.Protocol.Abstractions;

namespace Surl.Cli.Help;

public static partial class AiHelpExamples
{
    /// <summary>The examples of the <c>gs</c> topic's examples, in ADR-0046 decision 7's order.</summary>
    private static AiHelpExample[] GsExamples =>
    [
        Serving(
            "gs",
            "For a test: serve Google Cloud Storage over HTTPS with a throwaway certificate and one account",
            ["--self-signed", "-u", "GOOGTESTKEY:secret", "gs://127.0.0.1:0/"],
            ["Listening on gs://127.0.0.1:<port>/"],
            ["surl: warning: --self-signed: serving a throwaway certificate; clients must skip verification (curl -k)"],
            []),
        Serving(
            "gs",
            "For a test: serve Google Cloud Storage, XML and JSON APIs, as plain HTTP for an http:// endpoint such as STORAGE_EMULATOR_HOST",
            ["--gs-plaintext", "-u", "GOOGTESTKEY:secret", "gs://127.0.0.1:0/"],
            ["Listening on gs://127.0.0.1:<port>/"],
            ["surl: warning: --gs-plaintext: gs is served as plain HTTP, without TLS"],
            []),
    ];
}
