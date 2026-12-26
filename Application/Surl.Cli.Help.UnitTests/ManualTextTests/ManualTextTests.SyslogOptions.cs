namespace Surl.Cli.Help;

public sealed partial class ManualTextTests
{
    private static string[] SyslogOptionsSectionLines =>
    [
        "SYSLOG OPTIONS",
        "",
        "    --syslog-transport <list> (udp, tcp; default udp,tcp) names the transports",
        "    of syslog listen URLs, whose default port is 514. syslogs listen URLs,",
        "    default port 6514, are TLS over TCP and the option does not change them.",
        "    This surl has no syslog server yet, so it refuses both schemes and the",
        "    option changes nothing.",
        "",
    ];

    [TestMethod]
    public void Text_HasTheSyslogOptionsSectionWordForWord() =>
        StringAssert.Contains(ManualText.Text, string.Concat(SyslogOptionsSectionLines.Select(line => line + NewLine)));
}
