using Surl.Protocol.Abstractions;

namespace Surl.Cli.Help;

public static partial class AiHelpExamples
{
    /// <summary>The examples of the <c>surl</c> topic's examples, in ADR-0046 decision 7's order.</summary>
    private static AiHelpExample[] SurlExamples =>
    [
        Refused(
            "surl",
            "No listen URL",
            [],
            ["surl: " + CommandLineParser.NoUrlSpecified, "surl: " + CommandLineFailure.TryHelpLine],
            SurlExitCode.FailedInit),
        Serving("surl", "Read the listen URL from a config file", ["-K", "surl.cfg"], [ListeningOnHttp], [], ["curl http://127.0.0.1:<port>/"])
            with { Precondition = AiHelpExamplePrecondition.ConfigFileExists },
        Serving(
            "surl",
            "Serve HTTP on a Unix domain socket file",
            ["--unix-socket", "surl.sock", "http://localhost/"],
            ["Listening on http://localhost:80/ over unix://surl.sock"],
            [],
            ["curl --unix-socket surl.sock http://localhost/"]),
        Serving(
            "surl",
            "Serve HTTP on a Windows named pipe",
            ["--named-pipe", "surl-test", "http://localhost/"],
            ["Listening on http://localhost:80/ over npipe:////./pipe/surl-test"],
            [],
            []),
        Refused(
            "surl",
            "A named pipe and a Unix socket together",
            ["--named-pipe", "surl-test", "--unix-socket", "surl.sock", "http://localhost/"],
            ["surl: option --named-pipe: cannot be used with --unix-socket", "surl: " + CommandLineFailure.TryHelpLine],
            SurlExitCode.FailedInit),
        Refused(
            "surl",
            "A VM socket and a named pipe together",
            ["--vm-socket", "vsock:local:5000", "--named-pipe", "surl-test", "http://localhost/"],
            ["surl: option --vm-socket: cannot be used with --named-pipe", "surl: " + CommandLineFailure.TryHelpLine],
            SurlExitCode.FailedInit),
    ];
}
