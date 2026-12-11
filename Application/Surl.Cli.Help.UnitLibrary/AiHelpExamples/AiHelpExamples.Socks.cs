using Surl.Protocol.Abstractions;

namespace Surl.Cli.Help;

public static partial class AiHelpExamples
{
    /// <summary>The examples of the <c>socks</c> topic's examples, in ADR-0046 decision 7's order.</summary>
    private static AiHelpExample[] SocksExamples =>
    [
        Serving("socks", "Serve SOCKS5", ["socks5://127.0.0.1:0/"], ["Listening on socks5://127.0.0.1:<port>/"], [], ["curl --socks5 127.0.0.1:<port> http://<origin>/"]),
        Serving(
            "socks",
            "Serve SOCKS5 on a Unix domain socket file",
            ["--unix-socket", "surl-socks.sock", "socks5h://localhost"],
            ["Listening on socks5h://localhost:1080/ over unix://surl-socks.sock"],
            [],
            ["curl --proxy socks5h://localhost/surl-socks.sock http://<origin>/"]),
    ];
}
