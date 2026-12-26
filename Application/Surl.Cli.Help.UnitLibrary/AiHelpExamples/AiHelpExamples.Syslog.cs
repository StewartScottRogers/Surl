using Surl.Protocol.Abstractions;

namespace Surl.Cli.Help;

public static partial class AiHelpExamples
{
    /// <summary>The examples of the <c>syslog</c> topic's examples, in ADR-0046 decision 7's order.</summary>
    private static AiHelpExample[] SyslogExamples =>
    [
        Serving(
            "syslog",
            "For a test: collect syslog over UDP and TCP on one port",
            ["--allow-anonymous", "syslog://127.0.0.1:0/"],
            ["Listening on syslog://127.0.0.1:<port>/"],
            ["surl: warning: --allow-anonymous: most requests and logins are accepted without checking credentials (see surl --help --allow-anonymous)"],
            []),
        Serving(
            "syslog",
            "For a test: collect syslog over TLS with a throwaway certificate",
            ["--allow-anonymous", "--self-signed", "syslogs://127.0.0.1:0/"],
            ["Listening on syslogs://127.0.0.1:<port>/"],
            ["surl: warning: --allow-anonymous: most requests and logins are accepted without checking credentials (see surl --help --allow-anonymous)", "surl: warning: --self-signed: serving a throwaway certificate; clients must skip verification (curl -k)"],
            []),
        Refused(
            "syslog",
            "A syslog listen URL without --allow-anonymous is refused",
            ["syslog://127.0.0.1:0/"],
            ["surl: (2) syslog:// needs --allow-anonymous: nobody can log in over it"],
            SurlExitCode.FailedInit),
    ];
}
