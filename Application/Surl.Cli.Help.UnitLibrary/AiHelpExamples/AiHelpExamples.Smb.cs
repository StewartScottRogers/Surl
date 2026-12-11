using Surl.Protocol.Abstractions;

namespace Surl.Cli.Help;

public static partial class AiHelpExamples
{
    /// <summary>The examples of the <c>smb</c> topic's examples, in ADR-0046 decision 7's order.</summary>
    private static AiHelpExample[] SmbExamples =>
    [
        Serving(
            "smb",
            "Serve SMB shares to an NTLMv1 login",
            ["--auth", "ntlmv1", "-u", "alice:secret", "--directory", "<path>", "smb://127.0.0.1:0/"],
            ["Listening on smb://127.0.0.1:<port>/"],
            ["surl: warning: --auth: accepted methods are ntlmv1"],
            ["curl -u alice:secret smb://127.0.0.1:<port>/docs/readme.txt"]),
    ];
}
