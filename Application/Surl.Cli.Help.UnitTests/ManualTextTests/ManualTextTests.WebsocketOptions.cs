namespace Surl.Cli.Help;

public sealed partial class ManualTextTests
{
    private static string[] WebsocketOptionsSectionLines =>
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

    [TestMethod]
    public void Text_HasTheWebsocketOptionsSectionWordForWord() =>
        StringAssert.Contains(ManualText.Text, string.Concat(WebsocketOptionsSectionLines.Select(line => line + NewLine)));
}
