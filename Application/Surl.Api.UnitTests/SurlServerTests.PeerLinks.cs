namespace Surl.Api;

// BL-3117: SurlServerOptions.AllowPeerLinks is --allow-peer-links (ADR-0242 decision 1).
public sealed partial class SurlServerTests
{
    private const string PeerLinksWarningStart = "surl: warning: --allow-peer-links: ";

    [TestMethod]
    public async Task StartAsync_AllowPeerLinks_StartsAndWritesTheWarning()
    {
        using var log = new StringWriter();
        var seams = new ApiTestSeams();
        var options = ApiTestSeams.Options(Http);
        options.AllowPeerLinks = true;
        options.Log = log;

        await using var server = await SurlServer.StartAsync(options, seams.Host, TestContext.CancellationToken);

        StringAssert.Contains(log.ToString(), PeerLinksWarningStart);
    }

    [TestMethod]
    public async Task StartAsync_ByDefault_LeavesPeerLinksOffAndWritesNoWarning()
    {
        using var log = new StringWriter();
        var seams = new ApiTestSeams();
        var options = ApiTestSeams.Options(Http);
        options.Log = log;

        await using var server = await SurlServer.StartAsync(options, seams.Host, TestContext.CancellationToken);

        Assert.IsFalse(options.AllowPeerLinks);
        Assert.DoesNotContain(PeerLinksWarningStart, log.ToString());
    }
}
