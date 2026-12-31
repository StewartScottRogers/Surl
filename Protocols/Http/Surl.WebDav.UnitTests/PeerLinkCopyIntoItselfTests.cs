using Surl.Content;

namespace Surl.WebDav;

/// <summary>
/// A <c>COPY</c> or <c>MOVE</c> whose source and destination hold one another through a peer-made link is refused, as one
/// between a folder and its own member is (RFC 4918 section 9.8.5, <c>403</c>).
/// </summary>
[TestClass]
public sealed class PeerLinkCopyIntoItselfTests
{
    private static readonly ContentExposureOptions Links = new() { AllowUploads = true, AllowPeerLinks = true };

    private static ContentStore Store()
    {
        ContentStore store = WebDavTestContent.Store(Links);
        Link(store, "/docs/up", "/docs");
        Link(store, "/docs/live", "/readme.txt");
        Link(store, "/into", "/docs");
        return store;
    }

    private static void Link(ContentStore store, string path, string target) =>
        Assert.AreEqual(ContentLinkResult.Created, store.CreateLinkForTheTest(path, target));

    private static bool Exists(ContentStore store, string path) =>
        store.GetEntryStatus(store.MapRequestPathForCaller(path, WebDavTestContent.Caller)) is not null;

    private static Task<WebDavAnswer> CopyOrMove(ContentStore store, string path, string destination, bool isMove = false, string? depth = null)
    {
        var answerer = new CopyMoveAnswerer(store);
        var request = new WebDavRequest(path, depth, [], WebDavTestContent.Caller) { DestinationField = destination };
        return isMove ? answerer.AnswerMoveAsync(request, CancellationToken.None) : answerer.AnswerCopyAsync(request, CancellationToken.None);
    }

    [TestMethod]
    [DataRow("/docs/up", "/docs/new", DisplayName = "the link's target holds the destination")]
    [DataRow("/docs/up/", "/docs/new/", DisplayName = "with trailing slashes")]
    [DataRow("/into", "/docs/new", DisplayName = "a link outside the folder it names")]
    [DataRow("/docs", "/into/new", DisplayName = "the destination is reached through a link into the source")]
    public async Task Copy_IntoItselfThroughALink_Is403AndNothingIsMade(string source, string destination)
    {
        ContentStore store = Store();

        WebDavAnswer answer = await CopyOrMove(store, source, destination);

        Assert.AreEqual(403, answer.StatusCode);
        Assert.IsFalse(Exists(store, "/docs/new"));
    }

    [TestMethod]
    [DataRow("/docs/live", "/readme.txt", false, DisplayName = "COPY of a link over its own target")]
    [DataRow("/docs/up/note.md", "/docs/note.md", false, DisplayName = "COPY of a file over itself")]
    [DataRow("/docs/up/note.md", "/docs/note.md", true, DisplayName = "MOVE of a file over itself")]
    public async Task CopyOrMove_OverTheSameResourceThroughALink_Is403AndItStays(string source, string destination, bool isMove)
    {
        ContentStore store = Store();

        WebDavAnswer answer = await CopyOrMove(store, source, destination, isMove);

        Assert.AreEqual(403, answer.StatusCode);
        Assert.IsTrue(Exists(store, destination));
    }

    [TestMethod]
    public async Task Copy_OverALinkToTheSource_Is204AndReplacesTheLink()
    {
        ContentStore store = Store();

        WebDavAnswer answer = await CopyOrMove(store, "/readme.txt", "/docs/live");

        Assert.AreEqual(204, answer.StatusCode);
        Assert.IsNull(store.ReadLinkForTheTest("/docs/live"));
        Assert.IsTrue(Exists(store, "/readme.txt"));
    }

    [TestMethod]
    public async Task Move_ALinkIntoTheFolderItNames_Is201()
    {
        ContentStore store = Store();

        WebDavAnswer answer = await CopyOrMove(store, "/into", "/docs/moved", isMove: true);

        Assert.AreEqual(201, answer.StatusCode);
        Assert.AreEqual("/docs", store.ReadLinkForTheTest("/docs/moved"));
    }

    // A share on its own in-memory file system, so a link in the served root cannot be renamed into it and the MOVE
    // would otherwise copy the link's target.
    [TestMethod]
    public async Task Move_ALinkThatCannotBeRenamedIntoTheFolderItNames_Is403AndNothingIsMade()
    {
        var shareFileSystem = new InMemoryContentFileSystem(TimeProvider.System);
        var fileSystem = new InMemoryContentFileSystem(TimeProvider.System);
        WebDavTestContent.AddFile(shareFileSystem, Path.Join(InMemoryContentFileSystem.RootPath, "one.txt"), "1");
        var share = new ContentShare("team", InMemoryContentFileSystem.RootPath, shareFileSystem);
        var store = new ContentStore(InMemoryContentFileSystem.RootPath, fileSystem, Links, [share], []);
        Link(store, "/into", "/team");

        WebDavAnswer answer = await CopyOrMove(store, "/into", "/team/new", isMove: true);

        Assert.AreEqual(403, answer.StatusCode);
        Assert.IsFalse(Exists(store, "/team/new"));
        Assert.AreEqual("/team", store.ReadLinkForTheTest("/into"));
    }
}
