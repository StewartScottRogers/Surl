namespace Surl.Cli.Help;

public static partial class ManualText
{
    /// <summary>The manual's <c>AMQP OPTIONS</c> section, one line per element.</summary>
    private static IReadOnlyList<string> AmqpOptionsSection =>
    [
        "AMQP OPTIONS",
        "",
        "    The extended AMQP broker answers amqp and amqps listen URLs with AMQP",
        "    0-9-1 over the message bus the MQTT server shares. Every connection needs",
        "    an account, or --allow-anonymous. amqps is TLS from the first byte and",
        "    needs --cert, --self-signed or TLS-SRP. surl --aihelp amqp says more.",
        "",
    ];
}
