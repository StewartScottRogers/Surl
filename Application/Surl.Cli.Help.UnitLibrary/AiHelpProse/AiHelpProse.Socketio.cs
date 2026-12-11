namespace Surl.Cli.Help;

internal static partial class AiHelpProse
{
    /// <summary>The <c>socketio</c> topic's <c>About</c> paragraphs.</summary>
    private static IReadOnlyList<string> SocketioAbout =>
    [
        "The Socket.IO server answers Socket.IO clients for `socketio` and `socketios` listen URLs. It is an extended server (see the extended topic): it is judged by the Engine.IO protocol, 4th version, and the Socket.IO protocol, 5th version, not by upstream curl, which has no `socketio` scheme. One server answers both schemes, so its sessions and broadcasts span every Socket.IO listen URL of the run.",
        "A client reaches it at the path `/socket.io/` with `EIO=4`, over HTTP long-polling or a WebSocket upgrade; any other path is `404`. It serves the main namespace `/` only, because a listen URL has no path to name another.",
        "A session's first Socket.IO packet must be a CONNECT, and its login is judged by the accounts allowed on `socketio` (`--user`, `--user-file`). Without an account a login is refused unless `--allow-anonymous` is given, and a password over plain `socketio` is refused unless `--allow-plaintext-auth` is given.",
        "`socketio` is plain HTTP. `socketios` is the same server inside TLS from the first byte, so a `socketios` listen URL needs `--cert`, `--self-signed` or TLS-SRP (see the tls topic).",
    ];
}
