using System.Text;
using Surl.Protocol.Abstractions;

namespace Surl.Content;

[TestClass]
public sealed class ContentStoreOwnershipTests
{
    private static readonly string Root = Path.Join("/", "srv", "owned");

    private static readonly string TeamRoot = Path.Join("/", "srv", "team");

    private readonly RecordingSurlEventPublisher events = new();

    private readonly InMemoryContentFileSystem fileSystem = new(TimeProvider.System);

    [TestMethod]
    [DataRow("/a.txt")]
    [DataRow("/dir")]
    [DataRow("/")]
    public async Task GetEntryStatus_AnEntryNeverSet_IsOwnedByZeroAndZero(string requestPath)
    {
        ContentStore store = await StoreWithEntriesAsync();

        Assert.AreEqual((0u, 0u), OwnerOf(store, requestPath));
    }

    [TestMethod]
    [DataRow("/a.txt")]
    [DataRow("/dir")]
    [DataRow("/")]
    public async Task SetOwner_AFileADirectoryOrTheRoot_IsReportedAndPublishedWithTheExchange(string requestPath)
    {
        ContentStore store = await StoreWithEntriesAsync();
        ContentCaller caller = ContentCaller.Anonymous("sftp").WithExchange(7);

        ContentChangeResult result = store.SetOwner(store.MapRequestPathForCaller(requestPath, caller), 1000, uint.MaxValue);

        Assert.AreEqual(ContentChangeResult.Done, result);
        Assert.AreEqual((1000u, uint.MaxValue), OwnerOf(store, requestPath));
        CollectionAssert.AreEqual(new SurlEvent[] { OwnerChanged(requestPath, 7) }, events.Events.ToArray());
    }

    [TestMethod]
    public async Task SetOwner_ThatChangesNeitherId_IsDoneAndPublishesNothing()
    {
        ContentStore store = await StoreWithEntriesAsync();

        Assert.AreEqual(ContentChangeResult.Done, store.SetOwner(store.MapRequestPath("/a.txt"), 0, 0));
        Assert.IsEmpty(events.Events);
        store.SetOwner(store.MapRequestPath("/a.txt"), 5, 6);
        Assert.AreEqual(ContentChangeResult.Done, store.SetOwner(store.MapRequestPath("/a.txt"), 5, 6));

        Assert.HasCount(1, events.Events);
    }

    [TestMethod]
    public async Task SetOwner_BackToZeroAndZero_IsReportedAsNeverSetAndPublished()
    {
        ContentStore store = await StoreWithEntriesAsync();
        store.SetOwner(store.MapRequestPath("/a.txt"), 5, 6);

        Assert.AreEqual(ContentChangeResult.Done, store.SetOwner(store.MapRequestPath("/a.txt"), 0, 0));

        Assert.AreEqual((0u, 0u), OwnerOf(store, "/a.txt"));
        Assert.HasCount(2, events.Events);
    }

    [TestMethod]
    public async Task SetOwner_WithUploadsOff_IsNotPermitted()
    {
        ContentStore store = await StoreWithEntriesAsync(new ContentExposureOptions());

        Assert.AreEqual(ContentChangeResult.NotPermitted, store.SetOwner(store.MapRequestPath("/a.txt"), 1, 1));
        Assert.AreEqual((0u, 0u), OwnerOf(store, "/a.txt"));
        Assert.IsEmpty(events.Events);
    }

    [TestMethod]
    [DataRow("/missing")]
    [DataRow("/.hidden")]
    [DataRow("/.surl")]
    [DataRow("/a.txt/")]
    public async Task SetOwner_AMissingOrHiddenPath_IsAbsent(string requestPath)
    {
        ContentStore store = await StoreWithEntriesAsync(new ContentExposureOptions { AllowUploads = true });

        Assert.AreEqual(ContentChangeResult.Absent, store.SetOwner(store.MapRequestPath(requestPath), 1, 1));
        Assert.IsEmpty(events.Events);
    }

    [TestMethod]
    public async Task SetOwner_AReadOnlyFile_IsAllowed()
    {
        ContentStore store = await StoreWithEntriesAsync();
        store.SetFileReadOnlyForTheTest("/a.txt", true);

        Assert.AreEqual(ContentChangeResult.Done, store.SetOwner(store.MapRequestPath("/a.txt"), 1, 2));
        Assert.AreEqual((1u, 2u), OwnerOf(store, "/a.txt"));
    }

    [TestMethod]
    public async Task SetOwner_InAReadOnlyShareOrOneTheCallerMayOnlyRead_IsNotPermitted()
    {
        ContentStore readOnly = await StoreWithShareAsync(isReadOnly: true);
        ContentStore readGrant = await StoreWithShareAsync(grants: Grant("alice", ContentShareAccess.Read));
        ContentCaller alice = ContentCaller.ForAccount("alice", "sftp");

        Assert.AreEqual(ContentChangeResult.NotPermitted, readOnly.SetOwner(readOnly.MapRequestPath("/team/t.txt"), 1, 1));
        Assert.AreEqual(ContentChangeResult.NotPermitted, readGrant.SetOwner(readGrant.MapRequestPathForCaller("/team/t.txt", alice), 1, 1));
    }

    [TestMethod]
    public async Task SetOwner_UnderAShareTheCallerMayNotRead_IsKeptApartFromTheSharesOwnFile()
    {
        ContentStore store = await StoreWithShareAsync(grants: Grant("alice", ContentShareAccess.ReadWrite));
        ContentCaller alice = ContentCaller.ForAccount("alice", "sftp");
        ContentCaller bob = ContentCaller.ForAccount("bob", "sftp");

        Assert.AreEqual(ContentChangeResult.Absent, store.SetOwner(store.MapRequestPathForCaller("/team/t.txt", bob), 1, 1));
        await store.WriteUploadAsync(store.MapRequestPathForCaller("/team", bob), Bytes("x"), CancellationToken.None);
        Assert.AreEqual(ContentChangeResult.Done, store.SetOwner(store.MapRequestPathForCaller("/team", bob), 2, 2));

        ContentPathMapping share = store.MapRequestPathForCaller("/team", alice);
        Assert.AreEqual(0u, store.GetEntryStatus(share)!.OwnerId);
        Assert.AreEqual(2u, store.GetEntryStatus(store.MapRequestPathForCaller("/team", bob))!.OwnerId);
        Assert.AreEqual(2u, EntryNamed(store, "/", "team", bob).OwnerId);
        Assert.AreEqual(0u, EntryNamed(store, "/", "team", alice).OwnerId);
    }

    [TestMethod]
    public async Task ListDirectory_AndGetFileStatus_CarryTheOwner()
    {
        ContentStore store = await StoreWithEntriesAsync();
        store.SetOwner(store.MapRequestPath("/dir/b.txt"), 3, 4);
        store.SetOwner(store.MapRequestPath("/dir"), 5, 6);

        ContentDirectoryEntry file = EntryNamed(store, "/dir", "b.txt");
        ContentDirectoryEntry folder = EntryNamed(store, "/", "dir");
        ContentFileStatus status = store.GetFileStatus(store.MapRequestPath("/dir/b.txt"))!;

        Assert.AreEqual((3u, 4u), (file.OwnerId, file.GroupId));
        Assert.AreEqual((5u, 6u), (folder.OwnerId, folder.GroupId));
        Assert.AreEqual((3u, 4u), (status.OwnerId, status.GroupId));
        Assert.AreEqual(0u, EntryNamed(store, "/", "a.txt").OwnerId);
    }

    [TestMethod]
    public async Task RenameEntry_ADirectory_MovesItsRecordAndThoseBelow()
    {
        ContentStore store = await StoreWithEntriesAsync();
        store.SetOwner(store.MapRequestPath("/dir"), 1, 1);
        store.SetOwner(store.MapRequestPath("/dir/b.txt"), 2, 2);
        await SeedAsync(store, "/dirt", "y");
        store.SetOwner(store.MapRequestPath("/dirt"), 9, 9);

        Assert.AreEqual(ContentChangeResult.Done, store.RenameEntry(store.MapRequestPath("/dir"), store.MapRequestPath("/moved")));

        Assert.AreEqual((1u, 1u), OwnerOf(store, "/moved"));
        Assert.AreEqual((2u, 2u), OwnerOf(store, "/moved/b.txt"));
        Assert.AreEqual((9u, 9u), OwnerOf(store, "/dirt"));
        await SeedAsync(store, "/dir/b.txt", "again");
        Assert.AreEqual((0u, 0u), OwnerOf(store, "/dir/b.txt"));
    }

    [TestMethod]
    public async Task RenameEntry_OverAFile_DropsTheReplacedFilesRecord()
    {
        ContentStore store = await StoreWithEntriesAsync();
        store.SetOwner(store.MapRequestPath("/dir/b.txt"), 2, 2);

        Assert.AreEqual(ContentChangeResult.Done, store.RenameEntry(store.MapRequestPath("/a.txt"), store.MapRequestPath("/dir/b.txt")));

        Assert.AreEqual((0u, 0u), OwnerOf(store, "/dir/b.txt"));
    }

    [TestMethod]
    public async Task DeleteFile_RemoveEmptyDirectoryAndTheTestsDelete_DropTheRecord()
    {
        ContentStore store = await StoreWithEntriesAsync();
        store.SetOwner(store.MapRequestPath("/a.txt"), 1, 1);
        store.SetOwner(store.MapRequestPath("/dir/b.txt"), 1, 1);
        store.SetOwner(store.MapRequestPath("/dir"), 1, 1);

        store.DeleteFile(store.MapRequestPath("/a.txt"));
        store.DeleteFileForTheTest("/dir/b.txt");
        store.RemoveEmptyDirectory(store.MapRequestPath("/dir"));
        await SeedAsync(store, "/a.txt", "1");
        await SeedAsync(store, "/dir/b.txt", "2");

        Assert.AreEqual((0u, 0u), OwnerOf(store, "/a.txt"));
        Assert.AreEqual((0u, 0u), OwnerOf(store, "/dir"));
        Assert.AreEqual((0u, 0u), OwnerOf(store, "/dir/b.txt"));
    }

    [TestMethod]
    public async Task OverwritingAppendingAndResizing_KeepTheRecord()
    {
        ContentStore store = await StoreWithEntriesAsync();
        store.SetOwner(store.MapRequestPath("/a.txt"), 4, 5);

        await store.WriteUploadAsync(store.MapRequestPath("/a.txt"), Bytes("new"), CancellationToken.None);
        await store.AppendUploadAsync(store.MapRequestPath("/a.txt"), Bytes("more"), CancellationToken.None);
        ContentUploadOpeningOutcome opening = await store.OpenUploadAsync(store.MapRequestPath("/a.txt"), new ContentUploadOpening(true, true, false), CancellationToken.None);
        await using (ContentUploadSession session = opening.Session!)
        {
            await session.SetLengthAsync(1);
            await session.CommitAsync(CancellationToken.None);
        }

        Assert.AreEqual((4u, 5u), OwnerOf(store, "/a.txt"));
    }

    [TestMethod]
    public async Task ResetAsync_ForgetsEveryOwner()
    {
        ContentStore store = await StoreWithEntriesAsync();
        store.SetOwner(store.MapRequestPath("/"), 1, 1);

        await store.ResetAsync(null, CancellationToken.None);

        Assert.AreEqual((0u, 0u), OwnerOf(store, "/"));
    }

    [TestMethod]
    public async Task RestoreAsync_PutsTheSnapshotsOwnersBack()
    {
        ContentStore store = await StoreWithEntriesAsync();
        store.SetOwner(store.MapRequestPath("/a.txt"), 1, 2);
        ContentStoreSnapshot snapshot = await store.TakeSnapshotAsync(null, CancellationToken.None);
        store.SetOwner(store.MapRequestPath("/a.txt"), 7, 7);
        store.SetOwner(store.MapRequestPath("/dir"), 8, 8);

        await store.RestoreAsync(snapshot, CancellationToken.None);

        Assert.AreEqual((1u, 2u), OwnerOf(store, "/a.txt"));
        Assert.AreEqual((0u, 0u), OwnerOf(store, "/dir"));
    }

    [TestMethod]
    public async Task SetOwnerForTheTest_WithUploadsOffAndNoShareAccess_SetsAndPublishesWithNoExchange()
    {
        ContentStore store = await StoreWithShareAsync(
            isReadOnly: true,
            grants: new Dictionary<string, ContentShareAccess>(StringComparer.Ordinal),
            options: new ContentExposureOptions());

        Assert.AreEqual(ContentChangeResult.Done, store.SetOwnerForTheTest("/team/t.txt", 10, 20));
        Assert.AreEqual(ContentChangeResult.Done, store.SetOwnerForTheTest("/team/t.txt", 10, 20));

        ContentFileStatus status = store.GetFileStatus(store.MapRequestPathForTheTest("/team/t.txt"))!;
        Assert.AreEqual((10u, 20u), (status.OwnerId, status.GroupId));
        CollectionAssert.AreEqual(
            new SurlEvent[] { OwnerChanged("/team/t.txt", null), OwnerChanged("/team/t.txt", null) },
            events.Events.ToArray());
    }

    [TestMethod]
    public async Task SetOwnerForTheTest_NothingThere_IsAbsentAndARefusedPathThrows()
    {
        ContentStore store = await StoreWithEntriesAsync();

        Assert.AreEqual(ContentChangeResult.Absent, store.SetOwnerForTheTest("/missing", 1, 1));
        Assert.ThrowsExactly<ArgumentException>(() => store.SetOwnerForTheTest("/../x", 1, 1));
        Assert.IsEmpty(events.Events);
    }

    [TestMethod]
    public void SetOwner_PastTheMostRecordsKept_IsNotPermittedForANewEntryOnly()
    {
        var store = new ContentStore(Root, fileSystem, new ContentExposureOptions { AllowUploads = true });
        fileSystem.CreateDirectory(Root);
        for (int index = 0; index <= ContentStore.MaxOwnerRecords; index++)
        {
            fileSystem.CreateDirectory(Path.Join(Root, "d" + index));
        }

        for (int index = 0; index < ContentStore.MaxOwnerRecords; index++)
        {
            store.SetOwnerForTheTest("/d" + index, 1, 1);
        }

        string oneMore = "/d" + ContentStore.MaxOwnerRecords;
        Assert.AreEqual(ContentChangeResult.NotPermitted, store.SetOwner(store.MapRequestPath(oneMore), 1, 1));
        Assert.AreEqual(ContentChangeResult.NotPermitted, store.SetOwnerForTheTest(oneMore, 1, 1));
        Assert.AreEqual(ContentChangeResult.Done, store.SetOwner(store.MapRequestPath("/d0"), 2, 2));
        Assert.AreEqual(ContentChangeResult.Done, store.SetOwner(store.MapRequestPath(oneMore), 0, 0));
    }

    [TestMethod]
    public void SetOwner_OnlyAsksTheFileSystemWhereAndWhatTheEntryIs()
    {
        var recording = new UnitTestInMemoryContentFileSystem().AddDirectory(Root).AddFile(Path.Join(Root, "a.txt"));
        var store = new ContentStore(Root, recording, new ContentExposureOptions { AllowUploads = true });

        store.SetOwner(store.MapRequestPath("/a.txt"), 1, 1);

        Assert.IsTrue(recording.Calls.TrueForAll(call => call.StartsWith("ResolveFinalPath(", StringComparison.Ordinal) || call.StartsWith("GetEntryKind(", StringComparison.Ordinal)));
    }

    private static Stream Bytes(string text) => new MemoryStream(Encoding.UTF8.GetBytes(text));

    private static StoreChangedEvent OwnerChanged(string name, long? exchangeId) =>
        new(StoreKind.Content, StoreChange.OwnerChanged, name, null, exchangeId);

    private static (uint OwnerId, uint GroupId) OwnerOf(ContentStore store, string requestPath)
    {
        ContentEntryStatus status = store.GetEntryStatus(store.MapRequestPath(requestPath))!;
        return (status.OwnerId, status.GroupId);
    }

    private static ContentDirectoryEntry EntryNamed(ContentStore store, string directory, string name, ContentCaller? caller = null) =>
        store.ListDirectory(store.MapRequestPathForCaller(directory, caller ?? ContentCaller.Anonymous("sftp")), CancellationToken.None)
            .Entries.Single(entry => entry.Name == name);

    private static async Task SeedAsync(ContentStore store, string requestPath, string text) =>
        Assert.AreEqual(ContentUploadResult.Written, await store.SeedFileAsync(requestPath, Bytes(text), CancellationToken.None));

    // /a.txt and /dir/b.txt, written before the store is made, so they are its configured state and
    // publish nothing.
    private async Task<ContentStore> StoreWithEntriesAsync(ContentExposureOptions? options = null)
    {
        await CreateFileAsync(fileSystem, Path.Join(Root, "a.txt"));
        fileSystem.CreateDirectory(Path.Join(Root, "dir"));
        await CreateFileAsync(fileSystem, Path.Join(Root, "dir", "b.txt"));
        return new ContentStore(Root, fileSystem, options ?? new ContentExposureOptions { AllowUploads = true, ListDirectories = true }, [], [], events);
    }

    private async Task<ContentStore> StoreWithShareAsync(
        bool isReadOnly = false,
        IReadOnlyDictionary<string, ContentShareAccess>? grants = null,
        ContentExposureOptions? options = null)
    {
        var shared = new InMemoryContentFileSystem(TimeProvider.System);
        await CreateFileAsync(shared, Path.Join(TeamRoot, "t.txt"));
        fileSystem.CreateDirectory(Root);
        return new ContentStore(
            Root,
            fileSystem,
            options ?? new ContentExposureOptions { AllowUploads = true, ListDirectories = true },
            [new ContentShare("team", TeamRoot, shared) { IsReadOnly = isReadOnly, Grants = grants }],
            [],
            events);
    }

    private static Dictionary<string, ContentShareAccess> Grant(string account, ContentShareAccess access) =>
        new(StringComparer.Ordinal) { [account] = access };

    private static async Task CreateFileAsync(InMemoryContentFileSystem target, string location)
    {
        target.CreateDirectory(Path.GetDirectoryName(location)!);
        await using Stream stream = target.CreateFileForAsyncWrite(location);
        await stream.WriteAsync(Encoding.UTF8.GetBytes("abc"));
    }
}
