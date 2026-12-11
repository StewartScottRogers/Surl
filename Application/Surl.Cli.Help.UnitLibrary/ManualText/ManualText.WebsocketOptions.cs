namespace Surl.Cli.Help;

public static partial class ManualText
{
    /// <summary>The manual's <c>WEBSOCKET OPTIONS</c> section, one line per element.</summary>
    private static IReadOnlyList<string> WebsocketOptionsSection =>
    [
        "WEBSOCKET OPTIONS",
        "",
        "    The WebSocket server answers ws and wss listen URLs: it sends the file at",
        "    the upgrade request's path as one binary message, or a directory's",
        "    listing as one text message with --list-directories, then closes.",
        "    --ws-echo makes it echo every client message instead, without looking",
        "    up the path. wss needs --cert, --self-signed or TLS-SRP. surl --aihelp",
        "    websocket says how each upgrade and frame is answered.",
        "",
    ];
}
