namespace Surl.Api;

// BL-3075: SurlServerOptions.ShutdownGracePeriod is --shutdown-grace (ADR-0237).
public sealed partial class SurlServerArgumentsTests
{
    [TestMethod]
    [DataRow(0L, "0")]
    [DataRow(2_500_000L, "0.25")]
    public void Parse_ShutdownGracePeriod_ComposesWhatTheOptionComposes(long ticks, string word)
    {
        var options = ApiTestSeams.Options(HttpListenUrl);
        options.ShutdownGracePeriod = TimeSpan.FromTicks(ticks);

        var actual = AssertComposesAsSurl(options, HttpListenUrl, "--shutdown-grace", word);

        Assert.AreEqual(TimeSpan.FromTicks(ticks), actual.ShutdownGracePeriod);
    }

    [TestMethod]
    public void Compose_ShutdownGracePeriodNotGiven_AddsNoShutdownGraceWord()
    {
        var arguments = SurlServerArguments.Compose(ApiTestSeams.Options(HttpListenUrl));

        CollectionAssert.DoesNotContain(arguments.ToList(), "--shutdown-grace");
    }

    [TestMethod]
    [DataRow(-10_000_000L, DisplayName = "A second below zero")]
    [DataRow(-10_000L, DisplayName = "Timeout.InfiniteTimeSpan")]
    public void Compose_NegativeShutdownGracePeriod_IsMisuse(long ticks)
    {
        var options = ApiTestSeams.Options(HttpListenUrl);
        options.ShutdownGracePeriod = TimeSpan.FromTicks(ticks);

        var refusal = Assert.ThrowsExactly<ArgumentException>(() => SurlServerArguments.ThrowIfMisused(options));

        StringAssert.Contains(refusal.Message, "ShutdownGracePeriod");
    }
}
