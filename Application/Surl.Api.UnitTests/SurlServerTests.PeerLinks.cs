using Surl.Protocol.Abstractions;

namespace Surl.Api;

// BL-3117: SurlServerOptions.AllowPeerLinks is --allow-peer-links (ADR-0242 decision 1).
public sealed partial class SurlServerTests
{
    private const string PeerLinksWarningStart = "surl: warning: --allow-peer-links: ";

    [TestMethod]
    public async Task Files_CreateLinkAsync_ALinkIsReadBackAndPublishesLinkCreatedWithNoExchange()
    {
        var seams = new ApiTestSeams();
        var token = TestContext.CancellationToken;
        var options = ApiTestSeams.Options(Http);
        options.AllowPeerLinks = true;
        options.RecordExchanges = true;
        await using var server = await SurlServer.StartAsync(options, seams.Host, token);
        await server.Files.PutAsync("/dir/a.txt", "x"u8.ToArray(), token);

        await server.Files.CreateLinkAsync("/dir/l", "a.txt");
        var target = await server.Files.ReadLinkAsync("/dir/l", token);
        var created = server.FindEvents(new SurlEventQuery()).OfType<StoreChangedEvent>().Single(change => change.Change == StoreChange.LinkCreated);

        Assert.AreEqual("/dir/a.txt", target);
        Assert.AreEqual("/dir/l", created.Name);
        Assert.IsNull(created.ExchangeId);
    }

    [TestMethod]
    public async Task Files_CreateLinkAsync_PeerLinksOff_IsRefusedAndMakesNothing()
    {
        var seams = new ApiTestSeams();
        var token = TestContext.CancellationToken;
        var options = ApiTestSeams.Options(Http);
        options.RecordExchanges = true;
        await using var server = await SurlServer.StartAsync(options, seams.Host, token);

        var refused = await Assert.ThrowsExactlyAsync<SurlSeedRefusedException>(() => server.Files.CreateLinkAsync("/l", "/a.txt"));
        await Assert.ThrowsExactlyAsync<SurlNotFoundException>(() => server.Files.ReadLinkAsync("/l", token));

        Assert.AreEqual(StoreKind.Content, refused.Store);
        Assert.AreEqual("LinksOff", refused.Refusal);
        Assert.IsFalse(server.FindEvents(new SurlEventQuery()).OfType<StoreChangedEvent>().Any(change => change.Change == StoreChange.LinkCreated));
    }

    [TestMethod]
    public async Task Files_CreateLinkAsync_ARefusedTargetOrBadArgumentsAreRefused()
    {
        var seams = new ApiTestSeams();
        var token = TestContext.CancellationToken;
        var options = ApiTestSeams.Options(Http);
        options.AllowPeerLinks = true;
        await using var server = await SurlServer.StartAsync(options, seams.Host, token);

        var refused = await Assert.ThrowsExactlyAsync<SurlSeedRefusedException>(() => server.Files.CreateLinkAsync("/l", "/../x"));
        await Assert.ThrowsExactlyAsync<ArgumentNullException>(() => server.Files.CreateLinkAsync(null!, "/a"));
        await Assert.ThrowsExactlyAsync<ArgumentNullException>(() => server.Files.CreateLinkAsync("/l", null!));
        await Assert.ThrowsExactlyAsync<ArgumentException>(() => server.Files.CreateLinkAsync("relative", "/a"));
        await Assert.ThrowsExactlyAsync<ArgumentNullException>(() => server.Files.ReadLinkAsync(null!, token));
        await Assert.ThrowsExactlyAsync<SurlReadRefusedException>(() => server.Files.ReadLinkAsync("relative", token));
        await Assert.ThrowsExactlyAsync<SurlNotFoundException>(() => server.Files.ReadLinkAsync("/l", token));

        Assert.AreEqual("RefusedTarget", refused.Refusal);
    }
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
