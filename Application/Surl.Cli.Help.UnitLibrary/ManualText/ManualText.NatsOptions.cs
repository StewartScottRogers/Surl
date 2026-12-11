namespace Surl.Cli.Help;

public static partial class ManualText
{
    /// <summary>The manual's <c>NATS OPTIONS</c> section, one line per element.</summary>
    private static IReadOnlyList<string> NatsOptionsSection =>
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
}
