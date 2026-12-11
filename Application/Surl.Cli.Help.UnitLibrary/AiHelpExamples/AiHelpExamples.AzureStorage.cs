using Surl.Protocol.Abstractions;

namespace Surl.Cli.Help;

public static partial class AiHelpExamples
{
    /// <summary>The examples of the <c>azure-storage</c> topic's examples, in ADR-0046 decision 7's order.</summary>
    private static AiHelpExample[] AzureStorageExamples =>
    [
        Serving(
            "azure-storage",
            "For a test: serve Azure Blob Storage over HTTPS with a throwaway certificate",
            ["--self-signed", "-u", "devstoreaccount1:c2VjcmV0", "az://127.0.0.1:0/"],
            ["Listening on az://127.0.0.1:<port>/"],
            ["surl: warning: --self-signed: serving a throwaway certificate; clients must skip verification (curl -k)"],
            []),
        Serving(
            "azure-storage",
            "For a test: serve Azure Blob Storage as plain HTTP for an http:// endpoint",
            ["--az-plaintext", "-u", "devstoreaccount1:c2VjcmV0", "az://127.0.0.1:0/"],
            ["Listening on az://127.0.0.1:<port>/"],
            ["surl: warning: --az-plaintext: az is served as plain HTTP, without TLS"],
            []),
    ];
}
