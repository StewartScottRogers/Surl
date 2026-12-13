using Surl.Protocol.Abstractions;

namespace Surl.Cli.Help;

public static partial class AiHelpExamples
{
    /// <summary>The examples of the <c>wireguard</c> topic's examples, in ADR-0046 decision 7's order.</summary>
    private static AiHelpExample[] WireguardExamples =>
    [
        Serving(
            "wireguard",
            "For a test: serve the WireGuard peer for one client, with an HTTP server inside the tunnel and a repeatable key",
            ["--wireguard-seed", "1", "--wireguard-peer", "AQIDBAUGBwgJCgsMDQ4PEBESExQVFhcYGRobHB0eHyA=,10.77.0.2", "wireguard://127.0.0.1:0/", "http://10.77.0.1:80/"],
            ["Listening on wireguard://127.0.0.1:<port>/", "Listening on http://10.77.0.1:80/", "wireguard public key: IvSguqMp/P05ynBFGMSD4pCO7ztM3Cy3LRIFI1zP/Cs="],
            ["surl: warning: --wireguard-seed makes the WireGuard peer's keys guessable"],
            []),
    ];
}
