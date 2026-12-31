using Surl.Content;
using static Surl.Protocol.Ftp.FtpTestExchange;

namespace Surl.Protocol.Ftp;

/// <summary><c>DELE</c>, <c>RMD</c> and <c>RNFR</c>/<c>RNTO</c> of a peer-made link (ADR-0242 decision 8).</summary>
[TestClass]
public sealed class FtpPeerLinkTests
{
    public TestContext TestContext { get; set; } = null!;

    // /file (a link to /a.txt), /folder (a link to /dir) and /gone (dangling).
    private static ContentStore Store()
    {
        var store = new ContentStore(
            InMemoryContentFileSystem.RootPath, StandardFileSystem(), new ContentExposureOptions { AllowUploads = true, AllowPeerLinks = true });
        Assert.AreEqual(ContentLinkResult.Created, store.CreateLinkForTheTest("/file", "/a.txt"));
        Assert.AreEqual(ContentLinkResult.Created, store.CreateLinkForTheTest("/folder", "/dir"));
        Assert.AreEqual(ContentLinkResult.Created, store.CreateLinkForTheTest("/gone", "/missing"));
        return store;
    }

    [TestMethod]
    [DataRow("file")]
    [DataRow("folder")]
    [DataRow("gone")]
    public async Task Dele_ALink_RemovesTheLinkAndLeavesItsTarget(string link)
    {
        ContentStore store = Store();

        var written = await ServeLoggedInAsync($"DELE {link}\r\n", TestContext.CancellationToken, contentStore: store);

        Assert.AreEqual("250 File deleted\r\n", written);
        Assert.IsNull(store.ReadLinkForTheTest("/" + link));
        Assert.AreEqual(ContentEntryKind.File, store.GetEntryKind(store.MapRequestPath("/a.txt")));
        Assert.AreEqual(ContentEntryKind.Directory, store.GetEntryKind(store.MapRequestPath("/dir")));
    }

    [TestMethod]
    public async Task Rmd_ADirectoryLink_IsAnsweredAsAMissingDirectory()
    {
        ContentStore store = Store();

        var written = await ServeLoggedInAsync("RMD folder\r\n", TestContext.CancellationToken, contentStore: store);

        Assert.AreEqual("550 No such directory\r\n", written);
        Assert.AreEqual("/dir", store.ReadLinkForTheTest("/folder"));
    }

    [TestMethod]
    [DataRow("file", "/a.txt")]
    [DataRow("folder", "/dir")]
    [DataRow("gone", "/missing")]
    public async Task Rnto_ALink_RenamesTheLink(string link, string target)
    {
        ContentStore store = Store();

        var written = await ServeLoggedInAsync($"RNFR {link}\r\nRNTO moved\r\n", TestContext.CancellationToken, contentStore: store);

        Assert.AreEqual("350 Ready for RNTO\r\n250 Renamed\r\n", written);
        Assert.AreEqual(target, store.ReadLinkForTheTest("/moved"));
        Assert.IsNull(store.ReadLinkForTheTest("/" + link));
    }
}
