namespace Surl.Cli.Help;

/// <summary>What the help, manual and aihelp texts say of <c>--mqtt-hold-subscription &lt;count&gt;</c> (ADR-0014 Amendment 1, BL-1721).</summary>
[TestClass]
public sealed class MqttHoldSubscriptionHelpTests
{
    [TestMethod]
    public void Answer_HelpForTheOption_SaysHowCurlEnds()
    {
        var page = string.Join(' ', HelpText.Answer("--mqtt-hold-subscription").Output.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));

        StringAssert.Contains(page, "--mqtt-hold-subscription <count> Hold a subscribe open for live publishes. Default: off.");
        StringAssert.Contains(page, "so curl exits 0.");
        StringAssert.Contains(page, "curl's own --max-time ends the fetch with exit 28");
    }

    [TestMethod]
    public void Answer_Manual_SaysHowCurlEnds()
    {
        var manual = string.Join(' ', ManualText.Text.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));

        StringAssert.Contains(manual, "--mqtt-hold-subscription <count> holds every subscription");
        StringAssert.Contains(manual, "so curl exits 0. A count of 0 is never reached.");
        StringAssert.Contains(manual, "curl's own --max-time ends the fetch with exit 28");
    }

    [TestMethod]
    public void Answer_AiHelpMqtt_SaysHowCurlEnds()
    {
        var page = AiHelpText.Answer("mqtt").Output;

        StringAssert.Contains(page, "`--mqtt-hold-subscription <count>` holds every subscription");
        StringAssert.Contains(page, "and curl exits 0; a count of 0 is never reached.");
        StringAssert.Contains(page, "curl's own `--max-time` ends the fetch with exit 28");
    }
}
