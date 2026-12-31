using System.Text;

namespace Surl.Content;

[TestClass]
public sealed class ContentStoreOwnerPersistenceTests
{
    private static readonly string Root = Path.Join("/", "srv", "persisted");

    private static readonly string StateFolder = Path.Join(Root, ".surl");

    private static readonly string OwnersPath = Path.Join(StateFolder, "owners");

    private static readonly byte[] Header = "SURL-OWNERS-1\n"u8.ToArray();

    private readonly InMemoryContentFileSystem fileSystem = new(TimeProvider.System);

    public TestContext TestContext { get; set; } = null!;

    [TestMethod]
    public async Task LoadAndPersistOwnersAsync_ARecordWrittenByOneStore_IsReadByTheNextOverTheSameFolder()
    {
        ContentStore first = await LoadedStoreAsync();
        first.SetOwner(first.MapRequestPath("/a.txt"), 1000, uint.MaxValue);
        first.SetOwnerForTheTest("/dir", 0, 7);

        ContentStore second = await LoadedStoreAsync();

        Assert.AreEqual((1000u, uint.MaxValue), OwnerOf(second, "/a.txt"));
        Assert.AreEqual((0u, 7u), OwnerOf(second, "/dir"));
    }

    [TestMethod]
    public async Task SetOwner_WritesThePinnedBytesInOrdinalKeyOrder()
    {
        ContentStore store = await LoadedStoreAsync();

        store.SetOwnerForTheTest("/dir", 2, 3);
        store.SetOwnerForTheTest("/a.txt", 1000, 0);

        CollectionAssert.AreEqual(File(2, ("/a.txt", 1000, 0), ("/dir", 2, 3)), ReadOwnersFile());
        Assert.AreEqual(OwnersPath, store.OwnerRecordsPath);
        CollectionAssert.AreEqual(new[] { "owners" }, fileSystem.EnumerateDirectoryEntryNames(StateFolder).ToArray());
    }

    [TestMethod]
    public async Task RenameDeleteAndRemove_RewriteTheFileAsTheRecordsChange()
    {
        ContentStore store = await LoadedStoreAsync();
        store.SetOwnerForTheTest("/a.txt", 1, 1);
        store.SetOwnerForTheTest("/dir", 2, 2);
        store.SetOwnerForTheTest("/dir/b.txt", 3, 3);

        store.RenameEntry(store.MapRequestPath("/dir"), store.MapRequestPath("/moved"));
        CollectionAssert.AreEqual(File(3, ("/a.txt", 1, 1), ("/moved", 2, 2), ("/moved/b.txt", 3, 3)), ReadOwnersFile());

        store.DeleteFile(store.MapRequestPath("/moved/b.txt"));
        store.RemoveEmptyDirectory(store.MapRequestPath("/moved"));
        CollectionAssert.AreEqual(File(1, ("/a.txt", 1, 1)), ReadOwnersFile());

        store.DeleteFileForTheTest("/a.txt");
        CollectionAssert.AreEqual(File(0), ReadOwnersFile());
    }

    [TestMethod]
    public async Task ResetAndRestore_OfAStoreInMemory_RewriteTheFile()
    {
        ContentStore store = await LoadedStoreAsync();
        store.SetOwnerForTheTest("/a.txt", 1, 1);
        ContentStoreSnapshot snapshot = await store.TakeSnapshotAsync(null, TestContext.CancellationToken);

        await store.ResetAsync(null, TestContext.CancellationToken);
        CollectionAssert.AreEqual(File(0), ReadOwnersFile());

        await store.RestoreAsync(snapshot, TestContext.CancellationToken);
        CollectionAssert.AreEqual(File(1, ("/a.txt", 1, 1)), ReadOwnersFile());
    }

    [TestMethod]
    public async Task ChangesThatTouchNoRecord_WriteNothing()
    {
        ContentStore store = await LoadedStoreAsync();

        store.SetOwner(store.MapRequestPath("/a.txt"), 0, 0);
        store.RenameEntry(store.MapRequestPath("/a.txt"), store.MapRequestPath("/c.txt"));
        store.DeleteFile(store.MapRequestPath("/c.txt"));
        store.SaveUnsavedOwners();

        Assert.AreEqual(ContentEntryKind.None, fileSystem.GetEntryKind(OwnersPath));
    }

    [TestMethod]
    public async Task AStoreNeverToldToPersist_WritesNothing()
    {
        ContentStore store = await StoreAsync(fileSystem);

        store.SetOwnerForTheTest("/a.txt", 1, 1);
        store.SaveUnsavedOwners();

        Assert.IsNull(store.OwnerRecordsPath);
        Assert.AreEqual(ContentEntryKind.None, fileSystem.GetEntryKind(StateFolder));
    }

    [TestMethod]
    public async Task TheOwnersFile_IsNeverServed()
    {
        ContentStore store = await LoadedStoreAsync();
        store.SetOwnerForTheTest("/a.txt", 1, 1);

        ContentPathMapping mapping = store.MapRequestPath("/.surl/owners");

        Assert.IsNull(store.GetFileStatus(mapping));
        Assert.IsNull(store.GetEntryStatus(mapping));
        Assert.AreEqual(ContentChangeResult.Absent, store.DeleteFile(mapping));
        Assert.IsFalse(
            store.ListDirectory(store.MapRequestPath("/"), CancellationToken.None).Entries.Any(entry => entry.Name == ".surl"));
        Assert.AreEqual(ContentEntryKind.File, fileSystem.GetEntryKind(OwnersPath));
    }

    public static IEnumerable<object[]> MalformedFiles =>
    [
        ["no header", "not an owner record file\n"u8.ToArray()],
        ["empty", Array.Empty<byte>()],
        ["no count", Header],
        ["too many", Bytes(Header, UInt32(ContentStore.MaxOwnerRecords + 1))],
        ["truncated entry", Bytes(Header, UInt32(1), UInt32(6))],
        ["huge key length", Bytes(Header, UInt32(1), UInt32(uint.MaxValue))],
        ["bytes left over", Bytes(File(0), [0])],
        ["out of order", File(2, ("/b", 1, 1), ("/a", 1, 1))],
        ["twice", File(2, ("/a", 1, 1), ("/a", 1, 1))],
        ["relative key", File(1, ("a", 1, 1))],
        ["empty key", File(1, (string.Empty, 1, 1))],
        ["zero and zero", File(1, ("/a", 0, 0))],
        ["not UTF-8", Bytes(Header, UInt32(1), UInt32(2), [(byte)'/', 0xFF], UInt32(1), UInt32(1))],
    ];

    [TestMethod]
    [DynamicData(nameof(MalformedFiles))]
    public async Task LoadAndPersistOwnersAsync_AMalformedFile_IsRefusedAndLeftAsItIs(string what, byte[] bytes)
    {
        WriteOwnersFile(bytes);
        ContentStore store = await StoreAsync(fileSystem);

        var exception = await Assert.ThrowsExactlyAsync<OwnerRecordsLoadException>(
            () => store.LoadAndPersistOwnersAsync(TestContext.CancellationToken), what);

        Assert.AreEqual(OwnersPath, exception.FilePath);
        Assert.AreEqual(ContentStore.MalformedOwnerRecordsReason, exception.Message);
        Assert.IsNull(store.OwnerRecordsPath);
        CollectionAssert.AreEqual(bytes, ReadOwnersFile());
    }

    [TestMethod]
    public async Task LoadAndPersistOwnersAsync_AFileThatCannotBeRead_IsRefused()
    {
        WriteOwnersFile(File(0));
        var failing = new UnitTestFaultInjectingContentFileSystem(fileSystem) { OpenForReadFailure = new UnauthorizedAccessException("no") };
        ContentStore store = await StoreAsync(failing);

        var exception = await Assert.ThrowsExactlyAsync<OwnerRecordsLoadException>(
            () => store.LoadAndPersistOwnersAsync(TestContext.CancellationToken));

        Assert.AreEqual("The owner records could not be read.", exception.Message);
    }

    [TestMethod]
    public async Task AWriteThatFails_KeepsTheChangeAndIsReportedWhenSaved()
    {
        var failing = new UnitTestFaultInjectingContentFileSystem(fileSystem);
        ContentStore store = await StoreAsync(failing);
        await store.LoadAndPersistOwnersAsync(TestContext.CancellationToken);
        failing.MoveFailure = new IOException("disk full");
        failing.FailDelete = true;

        Assert.AreEqual(ContentChangeResult.Done, store.SetOwner(store.MapRequestPath("/a.txt"), 4, 5));
        var exception = Assert.ThrowsExactly<IOException>(store.SaveUnsavedOwners);

        Assert.AreEqual($"The owner records file {OwnersPath} could not be written.", exception.Message);
        Assert.AreSame(failing.MoveFailure, exception.InnerException);
        Assert.AreEqual((4u, 5u), OwnerOf(store, "/a.txt"));
        failing.MoveFailure = null;
        store.SaveUnsavedOwners();
        CollectionAssert.AreEqual(File(1, ("/a.txt", 4, 5)), ReadOwnersFile());
    }

    [TestMethod]
    public async Task AWriteThatFails_DeletesItsTemporaryFile()
    {
        var failing = new UnitTestFaultInjectingContentFileSystem(fileSystem) { MoveFailure = new IOException("no") };
        ContentStore store = await StoreAsync(failing);
        await store.LoadAndPersistOwnersAsync(TestContext.CancellationToken);

        store.SetOwnerForTheTest("/a.txt", 4, 5);

        Assert.IsEmpty(fileSystem.EnumerateDirectoryEntryNames(StateFolder));
    }

    private Task<ContentStore> LoadedStoreAsync() => LoadAsync(StoreAsync(fileSystem));

    private async Task<ContentStore> LoadAsync(Task<ContentStore> made)
    {
        ContentStore store = await made;
        await store.LoadAndPersistOwnersAsync(TestContext.CancellationToken);
        return store;
    }

    // /a.txt and /dir/b.txt under the root, made once.
    private async Task<ContentStore> StoreAsync(IContentFileSystem seam)
    {
        fileSystem.CreateDirectory(Path.Join(Root, "dir"));
        foreach (string path in new[] { Path.Join(Root, "a.txt"), Path.Join(Root, "dir", "b.txt") })
        {
            if (fileSystem.GetEntryKind(path) == ContentEntryKind.None)
            {
                await using Stream file = fileSystem.CreateFileForAsyncWrite(path);
            }
        }

        return new ContentStore(Root, seam, new ContentExposureOptions { AllowUploads = true, ListDirectories = true, ServeDotFiles = true });
    }

    private static (uint OwnerId, uint GroupId) OwnerOf(ContentStore store, string requestPath)
    {
        ContentEntryStatus status = store.GetEntryStatus(store.MapRequestPath(requestPath))!;
        return (status.OwnerId, status.GroupId);
    }

    private byte[] ReadOwnersFile()
    {
        using Stream file = fileSystem.OpenFileForAsyncRead(OwnersPath);
        using var bytes = new MemoryStream();
        file.CopyTo(bytes);
        return bytes.ToArray();
    }

    private void WriteOwnersFile(byte[] bytes)
    {
        fileSystem.CreateDirectory(StateFolder);
        using Stream file = fileSystem.CreateFileForAsyncWrite(OwnersPath);
        file.Write(bytes);
    }

    // The header, the count, then each key's length and UTF-8 bytes, owner and group, big-endian.
    private static byte[] File(int count, params (string Key, uint Owner, uint Group)[] entries) =>
        Bytes([
            Header,
            UInt32(count),
            .. entries.Select(entry => Bytes(
                UInt32(Encoding.UTF8.GetByteCount(entry.Key)), Encoding.UTF8.GetBytes(entry.Key), UInt32(entry.Owner), UInt32(entry.Group))),
        ]);

    private static byte[] UInt32(long value) =>
        [(byte)(value >> 24), (byte)(value >> 16), (byte)(value >> 8), (byte)value];

    private static byte[] Bytes(params byte[][] parts) => [.. parts.SelectMany(part => part)];
}
