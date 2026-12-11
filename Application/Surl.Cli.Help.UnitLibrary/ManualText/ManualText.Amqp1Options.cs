namespace Surl.Cli.Help;

public static partial class ManualText
{
    /// <summary>The manual's <c>AMQP 1.0 OPTIONS</c> section, one line per element.</summary>
    private static IReadOnlyList<string> Amqp1OptionsSection =>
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
}
