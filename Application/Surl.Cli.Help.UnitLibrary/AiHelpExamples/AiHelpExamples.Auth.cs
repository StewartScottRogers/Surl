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
    ];
}
