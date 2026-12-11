namespace Surl.Cli.Help;

public sealed partial class ManualTextTests
{
    private static string[] Amqp1OptionsSectionLines =>
    [
        "AMQP 1.0 OPTIONS",
        "",
        "    The extended AMQP 1.0 container answers amqp1 and amqp1s listen URLs with",
        "    OASIS AMQP 1.0 over the message bus the MQTT and NATS servers share. Every",
        "    connection logs in with SASL, or needs --allow-anonymous; PLAIN over amqp1",
        "    needs --allow-plaintext-auth. amqp1s needs --cert, --self-signed or",
        "    TLS-SRP, each of which also lets amqp1 answer a TLS header.",
        "    surl --aihelp amqp1 says more.",
        "",
    ];

    [TestMethod]
    public void Text_HasTheAmqp1OptionsSectionWordForWord() =>
        StringAssert.Contains(ManualText.Text, string.Concat(Amqp1OptionsSectionLines.Select(line => line + NewLine)));
}
