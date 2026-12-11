using Surl.Protocol.Abstractions;

namespace Surl.Cli.Help;

public static partial class AiHelpExamples
{
    /// <summary>The examples of the <c>tls</c> topic's examples, in ADR-0046 decision 7's order.</summary>
    private static AiHelpExample[] TlsExamples =>
    [
        Serving(
            "tls",
            "For a test: serve HTTPS with a throwaway certificate",
            ["--self-signed", "https://127.0.0.1:0/"],
            ["Listening on https://127.0.0.1:<port>/"],
            ["surl: warning: --self-signed: serving a throwaway certificate; clients must skip verification (curl -k)"],
            ["curl -k https://127.0.0.1:<port>/"]),
        Serving(
            "tls",
            "Serve HTTPS over TLS-SRP with one account and no certificate",
            ["--tlsauthtype", "SRP", "--tlsuser", "jsmith", "--tlspassword", "abc", "https://127.0.0.1:0/"],
            ["Listening on https://127.0.0.1:<port>/"],
            [],
            ["curl -k --tlsauthtype SRP --tlsuser jsmith --tlspassword abc https://127.0.0.1:<port>/"]),
        Refused(
            "tls",
            "TLS-SRP with a user and no password",
            ["--tlsuser", "jsmith", "https://127.0.0.1:0/"],
            ["surl: option --tlsuser: needs --tlspassword", "surl: " + CommandLineFailure.TryHelpLine],
            SurlExitCode.FailedInit),
        Refused(
            "tls",
            "A secure listen URL with no certificate",
            ["https://127.0.0.1:0/"],
            ["surl: (58) https://127.0.0.1:0/ needs a certificate: give --cert <file>, or --self-signed for a throwaway one"],
            SurlExitCode.CertificateProblem),
    ];
}
