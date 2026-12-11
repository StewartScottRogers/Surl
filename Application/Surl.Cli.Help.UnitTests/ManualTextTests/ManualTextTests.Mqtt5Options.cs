namespace Surl.Cli.Help;

public sealed partial class ManualTextTests
{
    private static string[] Mqtt5OptionsSectionLines =>
    [
        "MQTT 5 OPTIONS",
        "",
        "    --mqtt5-disconnect-after-retained makes the MQTT 5 broker answer a",
        "    SUBSCRIBE with SUBACK and the retained messages it releases, then send",
        "    DISCONNECT 0x00 and close, so a one-shot subscriber ends. It is off by",
        "    default.",
        "",
        "    A CONNECT may log in by MQTT 5.0 enhanced authentication: an",
        "    Authentication Method of SCRAM-SHA-256 or SCRAM-SHA-1 logs in as an",
        "    account when --auth names scram-sha-256 or scram-sha-1; otherwise, and",
        "    for every other method, it is answered CONNACK 0x8C.",
        "    surl --aihelp mqtt5 says more.",
        "",
    ];

    [TestMethod]
    public void Text_HasTheMqtt5OptionsSectionWordForWord() =>
        StringAssert.Contains(ManualText.Text, string.Concat(Mqtt5OptionsSectionLines.Select(line => line + NewLine)));
}
