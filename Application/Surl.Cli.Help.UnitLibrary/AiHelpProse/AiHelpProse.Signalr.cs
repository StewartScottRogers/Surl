namespace Surl.Cli.Help;

internal static partial class AiHelpProse
{
    /// <summary>The <c>signalr</c> topic's <c>About</c> paragraphs.</summary>
    private static IReadOnlyList<string> SignalrAbout =>
    [
        "The SignalR server answers SignalR clients for `signalr` and `signalrs` listen URLs. It is an extended server (see the extended topic): it is judged by the SignalR HubProtocol.md and TransportProtocols.md specifications, not by upstream curl, which has no `signalr` scheme. One server answers both schemes, so its connections span every SignalR listen URL of the run.",
        "The hub is served at `/` (a listen URL has no path to name another): a client negotiates at `/negotiate` and connects over WebSockets, server-sent events or long polling. Login is judged by the accounts allowed on `signalr` (`--user`, `--user-file`); without an account a login is refused unless `--allow-anonymous` is given.",
        "`signalr` is plain HTTP. `signalrs` is the same server inside TLS from the first byte, so a `signalrs` listen URL needs `--cert`, `--self-signed` or TLS-SRP (see the tls topic).",
    ];
}
