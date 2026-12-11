namespace Surl.Cli.Help;

public sealed partial class ManualTextTests
{
    private static string[] NatsOptionsSectionLines =>
    [
        "NATS OPTIONS",
        "",
        "    The extended NATS server answers nats and natss listen URLs with the NATS",
        "    client protocol over the message bus the MQTT server shares. Every",
        "    CONNECT needs an account, or --allow-anonymous; a password over nats needs",
        "    --allow-plaintext-auth. natss requires TLS before CONNECT and needs",
        "    --cert, --self-signed or TLS-SRP. surl --aihelp nats says how each",
        "    operation is answered.",
        "",
    ];

    [TestMethod]
    public void Text_HasTheNatsOptionsSectionWordForWord() =>
        StringAssert.Contains(ManualText.Text, string.Concat(NatsOptionsSectionLines.Select(line => line + NewLine)));
}
