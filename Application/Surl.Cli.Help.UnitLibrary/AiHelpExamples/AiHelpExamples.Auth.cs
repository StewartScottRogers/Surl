using Surl.Protocol.Abstractions;

namespace Surl.Cli.Help;

public static partial class AiHelpExamples
{
    /// <summary>The examples of the <c>auth</c> topic's examples, in ADR-0046 decision 7's order.</summary>
    private static AiHelpExample[] AuthExamples =>
    [
        Serving("auth", "Require a login", ["-u", "alice:secret", HttpListenUrl], [ListeningOnHttp], [], ["curl --digest -u alice:secret http://127.0.0.1:<port>/"]),
        Refused(
            "auth",
            "An LDAP account source over clear text",
            ["--user-ldap", "ldap://127.0.0.1:389/dc=example,dc=com;plaintext", HttpListenUrl],
            ["surl: (2) --user-ldap plaintext needs --allow-plaintext-auth"],
            SurlExitCode.FailedInit),
        Serving(
            "auth",
            "Read Kerberos service keys for Negotiate",
            ["--auth", "negotiate", "--keytab", "http.keytab", "--user-file", "users.txt", "http://0.0.0.0:8080/"],
            ["Listening on http://0.0.0.0:<port>/"],
            ["surl: warning: --auth: accepted methods are negotiate"],
            [])
            with { Precondition = AiHelpExamplePrecondition.KeytabAndUserFileExist },
        Serving(
            "auth",
            "For a test: an OAuth 2.0 token endpoint; fetch a token, then call the API with it (the token differs every run)",
            ["--oauth2-client", "app:s3cret", "--oauth2-allow-http", HttpListenUrl],
            [ListeningOnHttp],
            ["surl: warning: --oauth2-allow-http: OAuth 2.0 secrets and tokens may travel in clear text on a plain http listener"],
            [
                "curl -u app:s3cret -d grant_type=client_credentials http://127.0.0.1:<port>/oauth2/token",
                "curl --oauth2-bearer <token> http://127.0.0.1:<port>/hello.txt",
            ]),
    ];
}
