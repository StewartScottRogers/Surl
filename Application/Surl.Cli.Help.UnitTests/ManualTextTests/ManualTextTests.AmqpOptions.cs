namespace Surl.Cli.Help;

public sealed partial class ManualTextTests
{
    private static string[] AmqpOptionsSectionLines =>
    [
        "AMQP OPTIONS",
        "",
        "    The extended AMQP broker answers amqp and amqps listen URLs with AMQP",
        "    0-9-1 over the message bus the MQTT server shares. Every connection needs",
        "    an account, or --allow-anonymous. amqps is TLS from the first byte and",
        "    needs --cert, --self-signed or TLS-SRP. surl --aihelp amqp says more.",
        "",
    ];

    [TestMethod]
    public void Text_HasTheAmqpOptionsSectionWordForWord() =>
        StringAssert.Contains(ManualText.Text, string.Concat(AmqpOptionsSectionLines.Select(line => line + NewLine)));
}
