using Surl.Protocol.Abstractions;

namespace Surl.Cli.Help;

public static partial class AiHelpExamples
{
    /// <summary>The examples of the <c>oci</c> topic's examples, in ADR-0046 decision 7's order.</summary>
    private static AiHelpExample[] OciExamples =>
    [
        Serving(
            "oci",
            "For a test: serve an OCI registry over HTTPS with a throwaway certificate",
            ["--self-signed", "-u", "alice:secret", "oci://127.0.0.1:0/"],
            ["Listening on oci://127.0.0.1:<port>/"],
            ["surl: warning: --self-signed: serving a throwaway certificate; clients must skip verification (curl -k)"],
            ["curl -k -u alice:secret \"https://127.0.0.1:<port>/token?service=surl&scope=repository:<name>:pull\""]),
        Serving(
            "oci",
            "For a test: serve an OCI registry as plain HTTP for an http:// registry",
            ["--oci-plaintext", "--allow-anonymous", "oci://127.0.0.1:0/"],
            ["Listening on oci://127.0.0.1:<port>/"],
            [
                "surl: warning: --allow-anonymous: most requests and logins are accepted without checking credentials (see surl --help --allow-anonymous)",
                "surl: warning: --oci-plaintext: oci is served as plain HTTP, without TLS",
            ],
            ["curl http://127.0.0.1:<port>/v2/"]),
    ];
}
