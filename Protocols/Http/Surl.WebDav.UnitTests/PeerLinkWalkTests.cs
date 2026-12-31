using Surl.Content;

namespace Surl.WebDav;

/// <summary>
/// A walk never enters a directory reached through a peer-made link, and a delete or move of a link acts on the link
/// (ADR-0242 decisions 5 and 8).
/// </summary>
[TestClass]
public sealed class PeerLinkWalkTests
{
    private static readonly ContentExposureOptions Links = new() { AllowUploads = true, AllowPeerLinks = true };

    // /docs holds note.md, "up" (a link to /docs itself), "live" (a link to /readme.txt) and "gone" (dangling).
    private static ContentStore Store(ContentExposureOptions? options = null)
    {
        ContentStore store = WebDavTestContent.Store(options ?? Links);
        Link(store, "/docs/up", "/docs");
        Link(store, "/docs/live", "/readme.txt");
        Link(store, "/docs/gone", "/missing");
        return store;
    }

    private static void Link(ContentStore store, string path, string target) =>
        Assert.AreEqual(ContentLinkResult.Created, store.CreateLinkForTheTest(path, target));

    private static bool Exists(ContentStore store, string path) =>
        store.GetEntryStatus(store.MapRequestPathForCaller(path, WebDavTestContent.Caller)) is not null;

    private static WebDavAnswer Delete(ContentStore store, string path, string? depth = null) =>
        new DeleteAnswerer(store).Answer(new WebDavRequest(path, depth, [], WebDavTestContent.Caller), CancellationToken.None);

    private static Task<WebDavAnswer> CopyOrMove(ContentStore store, string path, string destination, bool isMove, WebDavState? state = null)
    {
        var answerer = new CopyMoveAnswerer(store, state);
        var request = new WebDavRequest(path, null, [], WebDavTestContent.Caller) { DestinationField = destination };
        return isMove ? answerer.AnswerMoveAsync(request, CancellationToken.None) : answerer.AnswerCopyAsync(request, CancellationToken.None);
    }

    [TestMethod]
    public void Propfind_DepthOneOfAFolderWithALinkToItself_ListsTheLinkAndNothingThroughIt()
    {
        ContentStore store = Store();

        WebDavAnswer answer = new PropfindAnswerer(store).Answer(WebDavTestContent.Request("/docs", "1"), CancellationToken.None);

        CollectionAssert.AreEquivalent(
            new[] { "/docs/", "/docs/live", "/docs/note.md", "/docs/up/" },
            WebDavTestContent.Hrefs(answer));
    }

    [TestMethod]
    public async Task Copy_AFolderWithALinkToItself_EndsAndCopiesNothingThroughIt()
    {
        ContentStore store = Store();

        WebDavAnswer answer = await CopyOrMove(store, "/docs", "/copy", isMove: false);

        Assert.AreEqual(201, answer.StatusCode);
        Assert.IsTrue(Exists(store, "/copy/note.md"));
        Assert.IsTrue(Exists(store, "/copy/live"));
        Assert.IsFalse(Exists(store, "/copy/up"));
    }

    [TestMethod]
    [DataRow(false, DisplayName = "listings off")]
    [DataRow(true, DisplayName = "listings on")]
    public void Delete_AFolderHoldingLiveAndDanglingLinks_Is204AndTheTargetsStay(bool listsDirectories)
    {
        ContentStore store = Store(Links with { ListDirectories = listsDirectories });
        Link(store, "/docs/home", "/");

        WebDavAnswer answer = Delete(store, "/docs/");

        Assert.AreEqual(204, answer.StatusCode);
        Assert.IsFalse(Exists(store, "/docs"));
        Assert.IsTrue(Exists(store, "/readme.txt"));
        Assert.IsTrue(Exists(store, "/a%20b.txt"));
    }

    [TestMethod]
    [DataRow("/docs/up")]
    [DataRow("/docs/up/")]
    [DataRow("/docs/gone")]
    [DataRow("/docs/live")]
    public void Delete_ALink_RemovesTheLinkAndNeverItsTarget(string path)
    {
        ContentStore store = Store();

        WebDavAnswer answer = Delete(store, path, "0");

        Assert.AreEqual(204, answer.StatusCode);
        Assert.IsNull(store.ReadLinkForTheTest(path.TrimEnd('/')));
        Assert.IsTrue(Exists(store, "/docs/note.md"));
        Assert.IsTrue(Exists(store, "/readme.txt"));
    }

    [TestMethod]
    public void Delete_ALinkWithUploadsOff_Is403AndTheLinkStays()
    {
        ContentStore store = Store(Links with { AllowUploads = false });

        WebDavAnswer answer = Delete(store, "/docs/gone");

        Assert.AreEqual(403, answer.StatusCode);
        Assert.AreEqual("/missing", store.ReadLinkForTheTest("/docs/gone"));
    }

    [TestMethod]
    public async Task Delete_ALockedLink_Is423()
    {
        ContentStore store = Store();
        var state = new WebDavState(TimeProvider.System, new SystemIdentifierRandom());
        Assert.AreEqual(200, (await new LockAnswerer(store, state).AnswerAsync(LockTestKit.Request("/docs/live", LockTestKit.ExclusiveBody), CancellationToken.None)).StatusCode);

        WebDavAnswer answer = new DeleteAnswerer(store, state).Answer(WebDavTestContent.Request("/docs/live", null), CancellationToken.None);

        Assert.AreEqual(423, answer.StatusCode);
    }

    [TestMethod]
    [DataRow("/docs/up", "/moved", "/docs")]
    [DataRow("/docs/up/", "/moved/", "/docs")]
    [DataRow("/docs/gone", "/moved", "/missing")]
    public async Task Move_ALink_RenamesTheLink(string source, string destination, string target)
    {
        ContentStore store = Store();

        WebDavAnswer answer = await CopyOrMove(store, source, destination, isMove: true);

        Assert.AreEqual(201, answer.StatusCode);
        Assert.AreEqual(target, store.ReadLinkForTheTest("/moved"));
        Assert.IsNull(store.ReadLinkForTheTest(source.TrimEnd('/')));
        Assert.IsTrue(Exists(store, "/docs/note.md"));
    }

    [TestMethod]
    public async Task Move_OverADanglingLink_Is204AndReplacesTheLink()
    {
        ContentStore store = Store();

        WebDavAnswer answer = await CopyOrMove(store, "/readme.txt", "/docs/gone", isMove: true);

        Assert.AreEqual(204, answer.StatusCode);
        Assert.IsNull(store.ReadLinkForTheTest("/docs/gone"));
        Assert.IsTrue(Exists(store, "/docs/gone"));
    }

    [TestMethod]
    public async Task Move_ADanglingLinkThatCannotBeRenamed_Is403AndTheLinkStays()
    {
        ContentStore store = Store(Links with { AllowUploads = false });

        WebDavAnswer answer = await CopyOrMove(store, "/docs/gone", "/moved", isMove: true);

        Assert.AreEqual(403, answer.StatusCode);
        Assert.AreEqual("/missing", store.ReadLinkForTheTest("/docs/gone"));
    }

    [TestMethod]
    public async Task Copy_ADanglingLink_Is404()
    {
        WebDavAnswer answer = await CopyOrMove(Store(), "/docs/gone", "/copy", isMove: false);

        Assert.AreEqual(404, answer.StatusCode);
    }
}
