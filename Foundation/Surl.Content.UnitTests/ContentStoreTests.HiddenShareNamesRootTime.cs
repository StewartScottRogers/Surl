namespace Surl.Content;

public sealed partial class ContentStoreTests
{
    // A file system that stamps a directory when an entry in it changes, as a disk does (ADR-0194
    // Amendment 2): a change at a hidden share's name happens in .surl/hidden-share-names, yet the
    // root's last write time must move as it does for a missing name.
    [TestMethod]
    [DataRow("write")]
    [DataRow("createDirectory")]
    [DataRow("deleteFile")]
    [DataRow("removeDirectory")]
    [DataRow("rename")]
    [DataRow("session")]
    public async Task ARootsLastWriteTime_AfterAChangeAtAHiddenShareName_MovesAsForAMissingName(string operation)
    {
        var stamping = new UnitTestDirectoryStampingContentFileSystem(MemoryWith(("a.txt", "a")));
        ContentStore store = StoreWith(stamping, GrantedShare(MemoryWith(("doc.txt", "secret")), ("alice", ContentShareAccess.ReadWrite)));
        await store.WriteUploadAsync(store.MapRequestPathForCaller("/warm", Bob), Bytes("w"), CancellationToken.None);

        foreach (string name in new[] { HiddenName, MissingName })
        {
            await SetUpForRootTimeAsync(store, operation, name);
            DateTimeOffset before = stamping.GetLastWriteTimeUtc(MemoryRoot);

            await ChangeForRootTimeAsync(store, operation, name);

            Assert.AreNotEqual(before, stamping.GetLastWriteTimeUtc(MemoryRoot), $"{operation} at {name}");
        }
    }

    [TestMethod]
    public async Task AWriteAtAHiddenShareName_WhenTheFileSystemRefusesToSetTimes_StillWrites()
    {
        var stamping = new UnitTestDirectoryStampingContentFileSystem(MemoryWith(("a.txt", "a")));
        ContentStore store = StoreWith(stamping, GrantedShare(MemoryWith(("doc.txt", "secret")), ("alice", ContentShareAccess.ReadWrite)));
        await store.WriteUploadAsync(store.MapRequestPathForCaller("/warm", Bob), Bytes("w"), CancellationToken.None);
        stamping.RefusesSettingTimes = true;

        ContentUploadResult result = await store.WriteUploadAsync(store.MapRequestPathForCaller($"/{HiddenName}", Bob), Bytes("x"), CancellationToken.None);

        Assert.AreEqual(ContentUploadResult.Written, result);
    }

    [TestMethod]
    public async Task AWriteAtAHiddenShareName_WhenTheFileSystemRefusesToReadTimes_StillWrites()
    {
        var stamping = new UnitTestDirectoryStampingContentFileSystem(MemoryWith(("a.txt", "a")));
        ContentStore store = StoreWith(stamping, GrantedShare(MemoryWith(("doc.txt", "secret")), ("alice", ContentShareAccess.ReadWrite)));
        await store.WriteUploadAsync(store.MapRequestPathForCaller("/warm", Bob), Bytes("w"), CancellationToken.None);
        stamping.RefusesReadingTimes = true;

        ContentUploadResult result = await store.WriteUploadAsync(store.MapRequestPathForCaller($"/{HiddenName}", Bob), Bytes("x"), CancellationToken.None);

        Assert.AreEqual(ContentUploadResult.Written, result);
    }

    [TestMethod]
    public async Task TheFirstWriteAtAHiddenShareName_BeforeTheFolderExists_Writes()
    {
        var stamping = new UnitTestDirectoryStampingContentFileSystem(MemoryWith(("a.txt", "a")));
        ContentStore store = StoreWith(stamping, GrantedShare(MemoryWith(("doc.txt", "secret")), ("alice", ContentShareAccess.ReadWrite)));

        ContentUploadResult result = await store.WriteUploadAsync(store.MapRequestPathForCaller($"/{HiddenName}", Bob), Bytes("x"), CancellationToken.None);

        Assert.AreEqual(ContentUploadResult.Written, result);
    }

    private static async Task SetUpForRootTimeAsync(ContentStore store, string operation, string name)
    {
        ContentPathMapping mapping = store.MapRequestPathForCaller($"/{name}", Bob);
        switch (operation)
        {
            case "deleteFile":
            case "rename":
                await store.WriteUploadAsync(mapping, Bytes("x"), CancellationToken.None);
                break;
            case "removeDirectory":
                Assert.AreEqual(ContentChangeResult.Done, store.CreateDirectory(mapping));
                break;
        }
    }

    private static async Task ChangeForRootTimeAsync(ContentStore store, string operation, string name)
    {
        ContentPathMapping mapping = store.MapRequestPathForCaller($"/{name}", Bob);
        switch (operation)
        {
            case "write":
                Assert.AreEqual(ContentUploadResult.Written, await store.WriteUploadAsync(mapping, Bytes("x"), CancellationToken.None));
                break;
            case "createDirectory":
                Assert.AreEqual(ContentChangeResult.Done, store.CreateDirectory(mapping));
                break;
            case "deleteFile":
                Assert.AreEqual(ContentChangeResult.Done, store.DeleteFile(mapping));
                break;
            case "removeDirectory":
                Assert.AreEqual(ContentChangeResult.Done, store.RemoveEmptyDirectory(mapping));
                break;
            case "rename":
                Assert.AreEqual(ContentChangeResult.Done, store.RenameEntry(mapping, store.MapRequestPathForCaller($"/{name}-2", Bob)));
                break;
            default:
                {
                    ContentUploadOpeningOutcome opened = await store.OpenUploadAsync(mapping, CreateOrTruncate, CancellationToken.None);
                    await using ContentUploadSession session = opened.Session!;
                    await session.WriteAtAsync(0, "x"u8.ToArray(), CancellationToken.None);
                    Assert.AreEqual(ContentUploadResult.Written, await session.CommitAsync(CancellationToken.None));
                    break;
                }
        }
    }
}
