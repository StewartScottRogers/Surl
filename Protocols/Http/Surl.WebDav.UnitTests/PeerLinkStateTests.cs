using System.Text;
using System.Xml.Linq;
using Surl.Content;

namespace Surl.WebDav;

/// <summary>
/// A dead property or a write lock set through a peer-made link, or on its target, is the target's, and deleting or moving
/// the link leaves it there (ADR-0242 decision 8).
/// </summary>
[TestClass]
public sealed class PeerLinkStateTests
{
    private const string Value = "kept-value";

    private const string Set =
        "<D:propertyupdate xmlns:D=\"DAV:\" xmlns:x=\"urn:x\"><D:set><D:prop><x:note>" + Value + "</x:note></D:prop></D:set></D:propertyupdate>";

    // "/link" names /readme.txt, "/folder" names /docs, "/docs/live" names /readme.txt and "/gone" names /missing.
    private static ContentStore Store()
    {
        ContentStore store = WebDavTestContent.Store(new ContentExposureOptions { AllowUploads = true, AllowPeerLinks = true });
        Link(store, "/link", "/readme.txt");
        Link(store, "/folder", "/docs");
        Link(store, "/docs/live", "/readme.txt");
        Link(store, "/gone", "/missing");
        return store;
    }

    private static void Link(ContentStore store, string path, string target) =>
        Assert.AreEqual(ContentLinkResult.Created, store.CreateLinkForTheTest(path, target));

    private static void SetProperty(ContentStore store, WebDavState state, string path) =>
        Assert.AreEqual(207, new ProppatchAnswerer(store, state).Answer(LockTestKit.Request(path, Set)).StatusCode);

    private static string Find(ContentStore store, WebDavState state, string path, string depth = "0") =>
        Encoding.UTF8.GetString(new PropfindAnswerer(store, state).Answer(LockTestKit.Request(path, depth: depth), CancellationToken.None).Body);

    private static async Task<string> LockAsync(ContentStore store, WebDavState state, string path, string? depth = null)
    {
        WebDavAnswer answer = await new LockAnswerer(store, state).AnswerAsync(LockTestKit.Request(path, LockTestKit.ExclusiveBody, depth), CancellationToken.None);
        Assert.AreEqual(200, answer.StatusCode);
        return LockTestKit.TokenOf(answer);
    }

    private static WebDavAnswer Proppatch(ContentStore store, WebDavState state, string path, string? ifField = null) =>
        new ProppatchAnswerer(store, state).Answer(LockTestKit.Request(path, Set, ifField: ifField));

    private static WebDavAnswer Delete(ContentStore store, WebDavState state, string path, string? ifField = null) =>
        new DeleteAnswerer(store, state).Answer(LockTestKit.Request(path, ifField: ifField), CancellationToken.None);

    private static Task<WebDavAnswer> Move(ContentStore store, WebDavState state, string path, string destination, string? ifField = null) =>
        new CopyMoveAnswerer(store, state).AnswerMoveAsync(LockTestKit.Request(path, ifField: ifField) with { DestinationField = destination }, CancellationToken.None);

    [TestMethod]
    [DataRow("/link", "/readme.txt")]
    [DataRow("/readme.txt", "/link")]
    [DataRow("/folder/note.md", "/docs/note.md")]
    public void Proppatch_UnderOneName_IsFoundUnderTheOther(string setAt, string foundAt)
    {
        ContentStore store = Store();
        var (state, _) = LockTestKit.NewState();

        SetProperty(store, state, setAt);

        StringAssert.Contains(Find(store, state, foundAt), Value);
    }

    [TestMethod]
    public void Propfind_OfAFolderHoldingALink_ListsTheTargetsPropertyAndLockUnderTheLinksName()
    {
        ContentStore store = Store();
        var (state, _) = LockTestKit.NewState();
        SetProperty(store, state, "/readme.txt");

        StringAssert.Contains(Find(store, state, "/docs", "1"), Value);
    }

    [TestMethod]
    [DataRow("/link", "/readme.txt")]
    [DataRow("/readme.txt", "/link")]
    [DataRow("/folder/note.md", "/docs/note.md")]
    public async Task Write_UnderTheOtherNameOfALockedResource_Is423WithoutTheTokenAndGoesOnWithIt(string lockedAt, string writtenAt)
    {
        ContentStore store = Store();
        var (state, _) = LockTestKit.NewState();
        string token = await LockAsync(store, state, lockedAt);

        Assert.AreEqual(423, Proppatch(store, state, writtenAt).StatusCode);
        Assert.AreEqual(207, Proppatch(store, state, writtenAt, $"(<{token}>)").StatusCode);
        Assert.AreEqual(207, Proppatch(store, state, writtenAt, $"<{lockedAt}> (<{token}>)").StatusCode);
        Assert.AreEqual(207, Proppatch(store, state, writtenAt, $"<{writtenAt}> (<{token}>)").StatusCode);
    }

    [TestMethod]
    public async Task Answers_ThroughALinkToALockedResource_NameTheRequestedPathAndNeverTheTarget()
    {
        ContentStore store = Store();
        var (state, _) = LockTestKit.NewState();
        await LockAsync(store, state, "/readme.txt");

        string refused = Encoding.UTF8.GetString(Proppatch(store, state, "/link").Body);
        string found = Find(store, state, "/link");
        WebDavAnswer again = await new LockAnswerer(store, state).AnswerAsync(LockTestKit.Request("/link", LockTestKit.ExclusiveBody), CancellationToken.None);

        Assert.AreEqual(423, again.StatusCode);
        foreach (string body in new[] { refused, found, Encoding.UTF8.GetString(again.Body) })
        {
            Assert.DoesNotContain("readme", body);
            StringAssert.Contains(body, ">/link<");
        }
    }

    [TestMethod]
    public async Task Answers_ThroughALinkedFolderWithALockedMember_NameTheMemberUnderTheLink()
    {
        ContentStore store = Store();
        var (state, _) = LockTestKit.NewState();
        await LockAsync(store, state, "/docs/note.md");

        WebDavAnswer deep = await new LockAnswerer(store, state).AnswerAsync(LockTestKit.Request("/folder", LockTestKit.ExclusiveBody), CancellationToken.None);

        Assert.AreEqual(207, deep.StatusCode);
        CollectionAssert.AreEqual(new[] { "/folder/note.md", "/folder/" }, WebDavTestContent.Hrefs(deep));
    }

    [TestMethod]
    public async Task Lock_ThroughALinkInAFolderLockedDeep_Is423()
    {
        ContentStore store = Store();
        var (state, _) = LockTestKit.NewState();
        await LockAsync(store, state, "/docs", "infinity");

        WebDavAnswer answer = await new LockAnswerer(store, state).AnswerAsync(LockTestKit.Request("/docs/live", LockTestKit.ExclusiveBody), CancellationToken.None);

        Assert.AreEqual(423, answer.StatusCode);
        Assert.AreEqual(423, Proppatch(store, state, "/docs/live").StatusCode);
    }

    [TestMethod]
    public async Task Unlock_AndRefresh_UnderTheOtherName_ActOnTheLock()
    {
        ContentStore store = Store();
        var (state, _) = LockTestKit.NewState();
        string token = await LockAsync(store, state, "/readme.txt");

        WebDavAnswer refreshed = await new LockAnswerer(store, state).AnswerAsync(LockTestKit.Request("/link", ifField: $"(<{token}>)"), CancellationToken.None);
        WebDavAnswer unlocked = new UnlockAnswerer(store, state).Answer(LockTestKit.Request("/link", lockToken: $"<{token}>"));

        Assert.AreEqual(200, refreshed.StatusCode);
        Assert.AreEqual(204, unlocked.StatusCode);
        Assert.IsEmpty(state.Locks.All());
    }

    [TestMethod]
    public async Task Unlock_AndRefresh_ThroughALinkWithTheTokenOfAFolderAboveTheLink_StillWork()
    {
        ContentStore store = Store();
        var (state, _) = LockTestKit.NewState();
        string token = await LockAsync(store, state, "/docs", "infinity");

        WebDavAnswer refreshed = await new LockAnswerer(store, state).AnswerAsync(LockTestKit.Request("/docs/live", ifField: $"(<{token}>)"), CancellationToken.None);
        WebDavAnswer unlocked = new UnlockAnswerer(store, state).Answer(LockTestKit.Request("/docs/live", lockToken: $"<{token}>"));

        Assert.AreEqual(200, refreshed.StatusCode);
        Assert.AreEqual(204, unlocked.StatusCode);
    }

    [TestMethod]
    [DataRow(false, 200)]
    [DataRow(true, 423)]
    public async Task Lock_ThroughALinkInAFolderLockedShared_IsGrantedOnlyWhenShared(bool exclusive, int expected)
    {
        ContentStore store = Store();
        var (state, _) = LockTestKit.NewState();
        Assert.AreEqual(200, (await new LockAnswerer(store, state).AnswerAsync(
            LockTestKit.Request("/docs", LockTestKit.SharedBody, "infinity"), CancellationToken.None)).StatusCode);

        WebDavAnswer answer = await new LockAnswerer(store, state).AnswerAsync(
            LockTestKit.Request("/docs/live", exclusive ? LockTestKit.ExclusiveBody : LockTestKit.SharedBody), CancellationToken.None);

        Assert.AreEqual(expected, answer.StatusCode);
    }

    [TestMethod]
    [DataRow(false, DisplayName = "delete")]
    [DataRow(true, DisplayName = "move")]
    public async Task RemovingALink_LeavesThePropertyAndTheLockWithTheTarget(bool moves)
    {
        ContentStore store = Store();
        var (state, _) = LockTestKit.NewState();
        SetProperty(store, state, "/link");
        string token = await LockAsync(store, state, "/readme.txt");

        WebDavAnswer refused = moves ? await Move(store, state, "/link", "/moved") : Delete(store, state, "/link");
        WebDavAnswer answer = moves ? await Move(store, state, "/link", "/moved", $"(<{token}>)") : Delete(store, state, "/link", $"(<{token}>)");

        Assert.AreEqual(423, refused.StatusCode);
        Assert.AreEqual(moves ? 201 : 204, answer.StatusCode);
        StringAssert.Contains(Find(store, state, "/readme.txt"), Value);
        Assert.AreEqual(423, Proppatch(store, state, "/readme.txt").StatusCode);
    }

    [TestMethod]
    public void DeletingAFolderThatHoldsALink_LeavesThePropertyWithTheTarget()
    {
        ContentStore store = Store();
        var (state, _) = LockTestKit.NewState();
        SetProperty(store, state, "/docs/live");

        Assert.AreEqual(204, Delete(store, state, "/docs/").StatusCode);
        StringAssert.Contains(Find(store, state, "/readme.txt"), Value);
    }

    [TestMethod]
    public void DeletingAndMovingThroughALinkedFolder_DropAndMoveTheTargetsProperty()
    {
        ContentStore store = Store();
        var (state, _) = LockTestKit.NewState();
        SetProperty(store, state, "/docs/note.md");

        Assert.AreEqual(201, Move(store, state, "/folder/note.md", "/folder/renamed.md").Result.StatusCode);
        StringAssert.Contains(Find(store, state, "/docs/renamed.md"), Value);
        Assert.AreEqual(204, Delete(store, state, "/folder/renamed.md").StatusCode);
        Assert.IsEmpty(state.Snapshot().DeadProperties);
    }

    [TestMethod]
    public async Task Copy_FromALink_CopiesTheTargetsProperties()
    {
        ContentStore store = Store();
        var (state, _) = LockTestKit.NewState();
        SetProperty(store, state, "/readme.txt");

        WebDavAnswer answer = await new CopyMoveAnswerer(store, state).AnswerCopyAsync(
            LockTestKit.Request("/link") with { DestinationField = "/copy" }, CancellationToken.None);

        Assert.AreEqual(201, answer.StatusCode);
        StringAssert.Contains(Find(store, state, "/copy"), Value);
    }
}
