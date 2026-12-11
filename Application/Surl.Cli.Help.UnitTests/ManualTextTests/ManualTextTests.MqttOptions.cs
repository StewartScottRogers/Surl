namespace Surl.Cli.Help;

public sealed partial class ManualTextTests
{
    private static string[] MqttOptionsSectionLines =>
    [
        "MQTT OPTIONS",
        "",
        "    --mqtt-hold-subscription <count> holds every subscription of an mqtt or",
        "    mqtts listener open: after SUBACK and the retained messages, surl sends",
        "    each later publish, from any protocol, and sends DISCONNECT right after",
        "    the PUBLISH that reaches the count, retained messages counted, so curl",
        "    exits 0. A count of 0 is never reached. Until the count is reached, curl's",
        "    own --max-time ends the fetch with exit 28 and what had arrived on",
        "    stdout, and a connection surl closes, on stop or at a limit, is exit 56.",
        "    Give curl -N to read each message as it arrives. Without the option, the",
        "    default, a subscribe ends with DISCONNECT after the retained messages.",
        "    surl --aihelp mqtt says more.",
        "",
    ];

    [TestMethod]
    public void Text_HasTheMqttOptionsSectionWordForWord() =>
        StringAssert.Contains(ManualText.Text, string.Concat(MqttOptionsSectionLines.Select(line => line + NewLine)));
}
