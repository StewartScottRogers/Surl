using Surl.Content;
using Surl.Protocol.Abstractions;

namespace Surl.WebDav;

[TestClass]
public sealed class DeleteAnswererTests
{
    private const string Forbidden = "HTTP/1.1 403 Forbidden";

    private static readonly ContentExposureOptions Uploads = new() { AllowUploads = true };

    private static WebDavAnswer Answer(string path, string? depth = null, ContentStore? store = null, CancellationToken cancellationToken = default) =>
        new DeleteAnswerer(store ?? WebDavTestContent.Store(Uploads))
            .Answer(new WebDavRequest(path, depth, [], WebDavTestContent.Caller), cancellationToken);

    private static bool Exists(ContentStore store, string path) =>
        store.GetEntryStatus(store.MapRequestPathForCaller(path, WebDavTestContent.Caller)) is not null;

    private static string Inside(params string[] parts) => Path.Join([InMemoryContentFileSystem.RootPath, .. parts]);

    [TestMethod]
    public void Constructor_NullStore_Throws()
    {
        Assert.ThrowsExactly<ArgumentNullException>(() => new DeleteAnswerer(null!));
    }

    [TestMethod]
    public void Answer_NullRequest_Throws()
    {
        var answerer = new DeleteAnswerer(WebDavTestContent.Store(Uploads));

        Assert.ThrowsExactly<ArgumentNullException>(() => answerer.Answer(null!, CancellationToken.None));
    }

    [TestMethod]
    public void Answer_File_Is204AndTheFileIsGone()
    {
        ContentStore store = WebDavTestContent.Store(Uploads);

        WebDavAnswer answer = Answer("/readme.txt", store: store);

        Assert.AreEqual(204, answer.StatusCode);
        Assert.IsFalse(Exists(store, "/readme.txt"));
    }

    [TestMethod]
    public void Answer_FileWithADepthOfZero_IgnoresTheDepth()
    {
        Assert.AreEqual(204, Answer("/readme.txt", "0").StatusCode);
    }

    [TestMethod]
    public void Answer_ReadOnlyFile_Is403AndTheFileStays()
    {
        ContentStore store = WebDavTestContent.Store(Uploads, fileSystem => fileSystem.SetFileReadOnly(Inside("readme.txt"), true));

        WebDavAnswer answer = Answer("/readme.txt", store: store);

        Assert.AreEqual(403, answer.StatusCode);
        Assert.IsTrue(Exists(store, "/readme.txt"));
    }

    [TestMethod]
    public void Answer_MissingPath_Is404()
    {
        Assert.AreEqual(404, Answer("/nothing").StatusCode);
    }

    [TestMethod]
    public void Answer_UploadsOffFile_Is403()
    {
        Assert.AreEqual(403, Answer("/readme.txt", store: WebDavTestContent.Store()).StatusCode);
    }

    // Section 9.6.1: a collection is deleted with every member.
    [TestMethod]
    [DataRow("/docs")]
    [DataRow("/docs/")]
    [DataRow("/docs", "infinity")]
    public void Answer_FolderWithMembers_Is204AndRemovesEveryMember(string path, string? depth = null)
    {
        ContentStore store = WebDavTestContent.Store(Uploads, fileSystem =>
        {
            fileSystem.CreateDirectory(Inside("docs", "sub"));
            fileSystem.CreateDirectory(Inside("docs", "sub", "deeper"));
            WebDavTestContent.AddFile(fileSystem, Inside("docs", "sub", "deeper", "x.txt"), "x");
            WebDavTestContent.AddFile(fileSystem, Inside("docs", "sub", "y y.txt"), "y");
        });

        WebDavAnswer answer = Answer(path, depth, store);

        Assert.AreEqual(204, answer.StatusCode);
        Assert.IsFalse(Exists(store, "/docs"));
        Assert.IsTrue(Exists(store, "/readme.txt"));
    }

    [TestMethod]
    public void Answer_EmptyFolder_Is204()
    {
        ContentStore store = WebDavTestContent.Store(Uploads, fileSystem => fileSystem.CreateDirectory(Inside("empty")));

        Assert.AreEqual(204, Answer("/empty", store: store).StatusCode);
        Assert.IsFalse(Exists(store, "/empty"));
    }

    [TestMethod]
    [DataRow("0")]
    [DataRow("1")]
    [DataRow("bogus")]
    public void Answer_FolderWithAFiniteDepth_Is400AndRemovesNothing(string depth)
    {
        ContentStore store = WebDavTestContent.Store(Uploads);

        WebDavAnswer answer = Answer("/docs", depth, store);

        Assert.AreEqual(400, answer.StatusCode);
        Assert.IsTrue(Exists(store, "/docs/note.md"));
    }

    [TestMethod]
    public void Answer_TheServedRoot_Is403AndRemovesNothing()
    {
        ContentStore store = WebDavTestContent.Store(Uploads);

        WebDavAnswer answer = Answer("/", store: store);

        Assert.AreEqual(403, answer.StatusCode);
        Assert.IsTrue(Exists(store, "/readme.txt"));
        Assert.IsTrue(Exists(store, "/docs/note.md"));
    }

    // Section 9.6.1: a member that cannot go is named in a 207, its ancestors are kept and not named, the rest goes.
    [TestMethod]
    public void Answer_FolderWithAReadOnlyMemberDeep_Is207NamingOnlyThatMemberAndKeepsItsAncestors()
    {
        ContentStore store = WebDavTestContent.Store(Uploads, fileSystem =>
        {
            fileSystem.CreateDirectory(Inside("docs", "sub"));
            WebDavTestContent.AddFile(fileSystem, Inside("docs", "sub", "locked file.txt"), "l");
            WebDavTestContent.AddFile(fileSystem, Inside("docs", "sub", "free.txt"), "f");
            fileSystem.SetFileReadOnly(Inside("docs", "sub", "locked file.txt"), true);
        });

        WebDavAnswer answer = Answer("/docs", store: store);

        Assert.AreEqual(207, answer.StatusCode);
        CollectionAssert.AreEqual(new[] { "/docs/sub/locked%20file.txt" }, WebDavTestContent.Hrefs(answer));
        Assert.AreEqual(Forbidden, WebDavTestContent.ResponseOf(answer, "/docs/sub/locked%20file.txt").Element(System.Xml.Linq.XName.Get("status", "DAV:"))!.Value);
        Assert.AreEqual("application/xml; charset=utf-8", WebDavTestContent.FieldOf(answer, "Content-Type"));
        Assert.AreEqual(answer.Body.Length.ToString(System.Globalization.CultureInfo.InvariantCulture), WebDavTestContent.FieldOf(answer, "Content-Length"));
        Assert.IsTrue(Exists(store, "/docs/sub/locked file.txt"));
        Assert.IsFalse(Exists(store, "/docs/sub/free.txt"));
        Assert.IsFalse(Exists(store, "/docs/note.md"));
    }

    // A folder holding an entry the listing hides cannot be emptied, so the folder itself is named.
    [TestMethod]
    public void Answer_FolderHoldingAHiddenEntry_Is207NamingTheFolder()
    {
        ContentStore store = WebDavTestContent.Store(Uploads, fileSystem =>
            WebDavTestContent.AddFile(fileSystem, Inside("docs", ".secret"), "s"));

        WebDavAnswer answer = Answer("/docs", store: store);

        Assert.AreEqual(207, answer.StatusCode);
        CollectionAssert.AreEqual(new[] { "/docs/" }, WebDavTestContent.Hrefs(answer));
        Assert.IsFalse(Exists(store, "/docs/note.md"));
    }

    [TestMethod]
    public void Answer_FolderHoldingEntriesWhoseNamesTheStoreRefuses_Is207NamingTheFolderAndKeepsThem()
    {
        ContentStore store = WebDavTestContent.Store(Uploads, fileSystem =>
        {
            WebDavTestContent.AddFile(fileSystem, Inside("docs", "trailing."), "c");
            fileSystem.CreateDirectory(Inside("docs", "con"));
        });

        WebDavAnswer answer = Answer("/docs", store: store);

        Assert.AreEqual(207, answer.StatusCode);
        CollectionAssert.AreEqual(new[] { "/docs/" }, WebDavTestContent.Hrefs(answer));
    }

    [TestMethod]
    public void Answer_FolderNestedPastTheLimit_Is207NamingTheFolderAtTheLimit()
    {
        ContentStore store = WebDavTestContent.Store(Uploads, fileSystem =>
        {
            string path = Inside("deep");
            fileSystem.CreateDirectory(path);
            for (int level = 1; level <= DeleteAnswerer.MaxFolderDepth; level++)
            {
                path = Path.Join(path, "d");
                fileSystem.CreateDirectory(path);
            }
        });

        WebDavAnswer answer = Answer("/deep", store: store);

        Assert.AreEqual(207, answer.StatusCode);
        string[] hrefs = WebDavTestContent.Hrefs(answer);
        Assert.HasCount(1, hrefs);
        Assert.AreEqual("/deep" + string.Concat(Enumerable.Repeat("/d", DeleteAnswerer.MaxFolderDepth)) + "/", hrefs[0]);
    }

    [TestMethod]
    public void Answer_FolderNestedAtTheLimit_Is204()
    {
        ContentStore store = WebDavTestContent.Store(Uploads, fileSystem =>
        {
            string path = Inside("deep");
            fileSystem.CreateDirectory(path);
            for (int level = 1; level < DeleteAnswerer.MaxFolderDepth; level++)
            {
                path = Path.Join(path, "d");
                fileSystem.CreateDirectory(path);
            }
        });

        Assert.AreEqual(204, Answer("/deep", store: store).StatusCode);
    }

    [TestMethod]
    public void Answer_MoreFailuresThanTheCap_NamesOnlyTheCap()
    {
        ContentStore store = WebDavTestContent.Store(Uploads, fileSystem =>
        {
            fileSystem.CreateDirectory(Inside("many"));
            for (int index = 0; index <= DeleteAnswerer.MaxFailuresNamed; index++)
            {
                string file = Inside("many", "f" + index);
                WebDavTestContent.AddFile(fileSystem, file, "x");
                fileSystem.SetFileReadOnly(file, true);
            }
        });

        WebDavAnswer answer = Answer("/many", store: store);

        Assert.AreEqual(207, answer.StatusCode);
        Assert.HasCount(DeleteAnswerer.MaxFailuresNamed, WebDavTestContent.Hrefs(answer));
    }

    [TestMethod]
    public void Answer_CancelledWhileAFolderIsListed_Throws()
    {
        using var source = new CancellationTokenSource();
        source.Cancel();

        Assert.ThrowsExactly<OperationCanceledException>(() => Answer("/docs", cancellationToken: source.Token));
    }

    [TestMethod]
    [DataRow("/../x")]
    [DataRow("/docs/%2e%2e/%2e%2e/x")]
    [DataRow("/%2E%2E")]
    public void Answer_Traversal_Is403AndRemovesNothing(string path)
    {
        ContentStore store = WebDavTestContent.Store(Uploads);

        Assert.AreEqual(403, Answer(path, store: store).StatusCode);
        Assert.IsTrue(Exists(store, "/readme.txt"));
    }

    [TestMethod]
    public void Answer_MalformedPath_Is400()
    {
        Assert.AreEqual(400, Answer("/bad%zz").StatusCode);
    }

    [TestMethod]
    public void Answer_OverlongPath_Is414()
    {
        Assert.AreEqual(414, Answer("/" + new string('a', WebDavWriteTarget.MaxRequestPathLength)).StatusCode);
    }

    [TestMethod]
    public void Answer_FileAndFolder_PublishTheContentStoreDeletedChangeForEachEntry()
    {
        var events = new RecordingSurlEventPublisher();
        var fileSystem = new InMemoryContentFileSystem(TimeProvider.System);
        fileSystem.CreateDirectory(Inside("d"));
        WebDavTestContent.AddFile(fileSystem, Inside("d", "one.txt"), "1");
        var store = new ContentStore(InMemoryContentFileSystem.RootPath, fileSystem, Uploads, [], [], events);
        ContentCaller caller = WebDavTestContent.Caller.WithExchange(9);

        WebDavAnswer answer = new DeleteAnswerer(store).Answer(new WebDavRequest("/d", null, [], caller), CancellationToken.None);

        Assert.AreEqual(204, answer.StatusCode);
        StoreChangedEvent[] changes = [.. events.Events.Cast<StoreChangedEvent>()];
        CollectionAssert.AreEqual(new[] { StoreChangeName.Deleted, StoreChangeName.Deleted }, changes.Select(change => change.Change).ToArray());
        CollectionAssert.AreEqual(new[] { 9L, 9L }, changes.Select(change => change.ExchangeId!.Value).ToArray());
    }

    private static WebDavAnswer AnswerWithLocks(ContentStore store, WebDavState state, string path, string? ifField = null) =>
        new DeleteAnswerer(store, state).Answer(new WebDavRequest(path, null, [], WebDavTestContent.Caller, ifField), CancellationToken.None);

    [TestMethod]
    public void Answer_AFolderWhoseMemberIsLocked_Is207NamingTheMemberWith423AndDeletesNothing()
    {
        ContentStore store = WebDavTestContent.Store(Uploads, fileSystem => WebDavTestContent.AddFile(fileSystem, Inside("docs", "other.txt"), "o"));
        WebDavState state = LockTestKit.NewState().State;
        state.Locks.TryGrant("/docs/note.md", true, false, null, "bob", 60, out WebDavLock? held);

        WebDavAnswer answer = AnswerWithLocks(store, state, "/docs");

        Assert.AreEqual(207, answer.StatusCode);
        CollectionAssert.AreEqual(new[] { "/docs/note.md" }, WebDavTestContent.Hrefs(answer));
        StringAssert.Contains(System.Text.Encoding.UTF8.GetString(answer.Body), "HTTP/1.1 423 Locked");
        Assert.IsTrue(Exists(store, "/docs/note.md"));
        Assert.IsTrue(Exists(store, "/docs/other.txt"));
        Assert.IsTrue(Exists(store, "/docs"));
        Assert.AreEqual(1, state.Locks.All().Count);
        Assert.IsNotNull(held);
    }

    [TestMethod]
    public void Answer_AFolderWhoseMemberIsLockedWithTheMembersTokenInIf_Is204AndTheFolderIsGone()
    {
        ContentStore store = WebDavTestContent.Store(Uploads);
        WebDavState state = LockTestKit.NewState().State;
        state.Locks.TryGrant("/docs/note.md", true, false, null, "bob", 60, out WebDavLock? held);

        WebDavAnswer answer = AnswerWithLocks(store, state, "/docs", "(<" + held!.Token + ">)");

        Assert.AreEqual(204, answer.StatusCode);
        Assert.IsFalse(Exists(store, "/docs"));
    }

    [TestMethod]
    public void Answer_AFolderWithTwoLockedMembersOneSubmitted_NamesOnlyTheOtherOne()
    {
        ContentStore store = WebDavTestContent.Store(Uploads, fileSystem => WebDavTestContent.AddFile(fileSystem, Inside("docs", "other.txt"), "o"));
        WebDavState state = LockTestKit.NewState().State;
        state.Locks.TryGrant("/docs/note.md", true, false, null, "bob", 60, out WebDavLock? first);
        state.Locks.TryGrant("/docs/other.txt", true, false, null, "bob", 60, out _);

        WebDavAnswer answer = AnswerWithLocks(store, state, "/docs", "(<" + first!.Token + ">)");

        Assert.AreEqual(207, answer.StatusCode);
        CollectionAssert.AreEqual(new[] { "/docs/other.txt" }, WebDavTestContent.Hrefs(answer));
    }

    [TestMethod]
    public void Answer_AFolderWhoseMemberAndWhoseOwnLockAreInTheWay_StaysAPlain423NamingTheFolder()
    {
        ContentStore store = WebDavTestContent.Store(Uploads);
        WebDavState state = LockTestKit.NewState().State;
        state.Locks.TryGrant("/docs/note.md", true, false, null, "bob", 60, out _);
        state.Locks.TryGrant("/docs", true, false, null, "bob", 60, out _);

        WebDavAnswer answer = AnswerWithLocks(store, state, "/docs");

        Assert.AreEqual(423, answer.StatusCode);
        StringAssert.Contains(System.Text.Encoding.UTF8.GetString(answer.Body), "lock-token-submitted");
        Assert.IsTrue(Exists(store, "/docs/note.md"));
    }
}
