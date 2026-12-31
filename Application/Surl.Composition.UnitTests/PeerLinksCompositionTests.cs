using Surl.Cli;
using Surl.Output;

namespace Surl.Composition;

/// <summary>
/// <c>--allow-peer-links</c> composed into the one content store and its start warning (ADR-0242 decision 1, BL-3117),
/// over <see cref="FakeListenerFactory"/> and <see cref="StartTestSeams"/>, with no network.
/// </summary>
[TestClass]
public sealed class PeerLinksCompositionTests
{
    public TestContext TestContext { get; set; } = null!;

    [TestMethod]
    public async Task ComposeAsync_AllowPeerLinks_TurnsTheContentStoresSwitchOnWithTheInstancesClock()
    {
        var seams = new StartTestSeams(new FakeListenerFactory());
        await using var serving = await ComposeAsync(seams, "--allow-peer-links");

        Assert.IsTrue(serving.Stores.Content.ExposureOptions.AllowPeerLinks);
        Assert.AreSame(seams.Seams.TimeProvider, serving.Stores.Content.LinkClock);
    }

    [TestMethod]
    public async Task ComposeAsync_WithoutAllowPeerLinks_LeavesTheContentStoresSwitchOff()
    {
        await using var serving = await ComposeAsync(new StartTestSeams(new FakeListenerFactory()));

        Assert.IsFalse(serving.Stores.Content.ExposureOptions.AllowPeerLinks);
    }

    [TestMethod]
    public async Task ServeAsync_AllowPeerLinks_WritesTheWarningOnce()
    {
        var log = await StartAndReadLogAsync("--allow-peer-links");

        var first = log.IndexOf(SurlServerComposition.PeerLinksWarning + Environment.NewLine, StringComparison.Ordinal);
        Assert.IsGreaterThanOrEqualTo(0, first);
        Assert.AreEqual(first, log.LastIndexOf(SurlServerComposition.PeerLinksWarning, StringComparison.Ordinal));
    }

    [TestMethod]
    public async Task ServeAsync_WithoutAllowPeerLinks_WritesNoPeerLinksWarning()
    {
        var log = await StartAndReadLogAsync("--allow-uploads");

        Assert.DoesNotContain("--allow-peer-links", log);
    }

    [TestMethod]
    public void WritePeerLinksWarning_AllowPeerLinks_WritesTheWarningAdr0242Pins()
    {
        using var log = new StringWriter();

        SurlServerComposition.WritePeerLinksWarning(new SurlCommandLine { LogLevel = LogLevel.Info, AllowPeerLinks = true }, log);

        Assert.AreEqual(
            "surl: warning: --allow-peer-links: a peer that may upload can make links in the served content, "
            + "and whoever reads or writes a link's path reads or writes its target" + Environment.NewLine,
            log.ToString());
    }

    [TestMethod]
    public void WritePeerLinksWarning_BelowInfo_WritesNothing()
    {
        using var log = new StringWriter();

        SurlServerComposition.WritePeerLinksWarning(new SurlCommandLine { LogLevel = LogLevel.Info - 1, AllowPeerLinks = true }, log);

        Assert.AreEqual(string.Empty, log.ToString());
    }

    [TestMethod]
    public async Task ServeAsync_McpStdioWithAllowPeerLinks_WritesTheWarning()
    {
        using var input = new MemoryStream();
        using var output = new MemoryStream();
        using var log = new StringWriter();

        await McpStdioComposition.ServeAsync(
            CommandLineParser.Parse(["--allow-peer-links", "mcp+stdio:"], ["mcp+stdio"]).CommandLine!, TimeProvider.System, input, output, log, TestContext.CancellationToken);

        StringAssert.StartsWith(log.ToString(), SurlServerComposition.PeerLinksWarning + Environment.NewLine);
    }

    private async Task<ComposedServing> ComposeAsync(StartTestSeams seams, params string[] options)
    {
        var start = await SurlServerComposition.ComposeAsync(
            StartTestSeams.Parse([.. options, "--allow-anonymous", "http://127.0.0.1:0/"]), seams.Seams, TestContext.CancellationToken);
        return start.Serving!;
    }

    private async Task<string> StartAndReadLogAsync(params string[] options)
    {
        await using var serving = await ComposeAsync(new StartTestSeams(new FakeListenerFactory()), options);
        using var log = new StringWriter();
        using var stop = CancellationTokenSource.CreateLinkedTokenSource(TestContext.CancellationToken);
        await stop.CancelAsync();

        await serving.ServeAsync(StartTestSeams.Outputs(log), stop.Token);

        return log.ToString();
    }
}
