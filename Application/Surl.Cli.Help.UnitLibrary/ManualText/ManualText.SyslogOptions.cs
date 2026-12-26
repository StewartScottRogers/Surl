namespace Surl.Cli.Help;

public static partial class ManualText
{
    /// <summary>The manual's <c>SYSLOG OPTIONS</c> section, one line per element.</summary>
    private static IReadOnlyList<string> SyslogOptionsSection =>
    [
        "SYSLOG OPTIONS",
        "",
        "    --syslog-transport <list> (udp, tcp; default udp,tcp) names the transports",
        "    of syslog listen URLs, whose default port is 514. syslogs listen URLs,",
        "    default port 6514, are TLS over TCP and the option does not change them.",
        "    Nothing in syslog logs in: syslog needs --allow-anonymous, and syslogs",
        "    needs --cert or --self-signed and either --cacert or --allow-anonymous.",
        "    Each message is published to the message bus on",
        "    syslog/<facility>/<severity>, or syslog/malformed, and nothing is sent",
        "    back to the sender.",
        "",
    ];
}
