namespace Surl.Cli.Help;

public static partial class ManualText
{
    /// <summary>The manual's <c>STOMP OPTIONS</c> section, one line per element.</summary>
    private static IReadOnlyList<string> StompOptionsSection =>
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
}
