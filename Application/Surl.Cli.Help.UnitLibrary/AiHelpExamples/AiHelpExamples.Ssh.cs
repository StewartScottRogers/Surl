using Surl.Protocol.Abstractions;

namespace Surl.Cli.Help;

public static partial class AiHelpExamples
{
    /// <summary>The examples of the <c>ssh</c> topic's examples, in ADR-0046 decision 7's order.</summary>
    private static AiHelpExample[] SshExamples =>
    [
        Refused(
            "ssh",
            "An SFTP listen URL with no host key",
            ["sftp://127.0.0.1:0/"],
            ["surl: (2) sftp://127.0.0.1:0/ needs a host key: give --hostkey <file>, or --throwaway-hostkey for a throwaway one"],
            SurlExitCode.FailedInit),
    ];
}
