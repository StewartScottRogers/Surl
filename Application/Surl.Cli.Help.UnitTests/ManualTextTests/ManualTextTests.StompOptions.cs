namespace Surl.Cli.Help;

public sealed partial class ManualTextTests
{
    private static string[] StompOptionsSectionLines =>
    [
        "STOMP OPTIONS",
        "",
        "    The extended STOMP broker answers stomp and stomps listen URLs with STOMP",
        "    1.2 over the message bus the MQTT server shares. Every CONNECT needs an",
        "    account, or --allow-anonymous; a password over stomp needs",
        "    --allow-plaintext-auth. stomps is TLS from the first byte and needs",
        "    --cert, --self-signed or TLS-SRP. surl --aihelp stomp says how each frame",
        "    is answered.",
        "",
    ];

    [TestMethod]
    public void Text_HasTheStompOptionsSectionWordForWord() =>
        StringAssert.Contains(ManualText.Text, string.Concat(StompOptionsSectionLines.Select(line => line + NewLine)));
}
