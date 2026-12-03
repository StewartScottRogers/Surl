using Surl.Protocol.Abstractions;

namespace Surl.Content;

public sealed partial class ContentStoreTests
{
    [TestMethod]
    public async Task ListDirectory_ReadOnlyFileWritableFileAndDirectory_FlagsOnlyTheReadOnlyFile()
    {
        InMemoryContentFileSystem fileSystem = await KeptFilesAsync();
        fileSystem.CreateDirectory(Path.Join(MemoryRoot, "folder"));
        var store = new ContentStore(MemoryRoot, fileSystem, ContentExposureOptions.ServeEverythingInsideTheRoot);

        ContentDirectoryListing listing = store.ListDirectory(store.MapRequestPath("/"), CancellationToken.None);

        CollectionAssert.AreEquivalent(
            new[] { ("folder", false), ("ro.txt", true), ("rw.txt", false) },
            listing.Entries.Select(entry => (entry.Name, entry.IsReadOnly)).ToArray());
    }

    [TestMethod]
    [DataRow("/ro.txt", true)]
    [DataRow("/rw.txt", false)]
    [DataRow("/", false)]
    public async Task GetEntryStatus_ReadOnlyFileWritableFileAndDirectory_FlagsOnlyTheReadOnlyFile(string requestPath, bool isReadOnly)
    {
        (ContentStore store, _) = await ReadOnlyFileStoreAsync();

        ContentEntryStatus? status = store.GetEntryStatus(store.MapRequestPath(requestPath));

        Assert.AreEqual(isReadOnly, status!.IsReadOnly);
    }

    [TestMethod]
    [DataRow("/ro.txt", true)]
    [DataRow("/rw.txt", false)]
    public async Task GetFileStatus_ReadOnlyAndWritableFile_FlagsOnlyTheReadOnlyFile(string requestPath, bool isReadOnly)
    {
        (ContentStore store, _) = await ReadOnlyFileStoreAsync();

        ContentFileStatus? status = store.GetFileStatus(store.MapRequestPath(requestPath));

        Assert.AreEqual(isReadOnly, status!.IsReadOnly);
    }

    [TestMethod]
    public async Task SetFileReadOnlyForTheTest_WithUploadsOff_RefusesAnUploadUntilUndoneAndPublishesBothChanges()
    {
        var events = new RecordingSurlEventPublisher();
        InMemoryContentFileSystem fileSystem = await KeptFilesAsync();
        var store = new ContentStore(MemoryRoot, fileSystem, UploadsOn, [], [], events);
        var uploadsOff = new ContentStore(MemoryRoot, fileSystem, new ContentExposureOptions());

        Assert.AreEqual(ContentChangeResult.Done, uploadsOff.SetFileReadOnlyForTheTest("/rw.txt", true));
        Assert.AreEqual(ContentUploadResult.NotPermitted, await UploadAsync(store, "/rw.txt", Bytes("new"), appending: false));
        Assert.AreEqual(ContentChangeResult.Done, store.SetFileReadOnlyForTheTest("/rw.txt", true));
        Assert.AreEqual(ContentChangeResult.Done, store.SetFileReadOnlyForTheTest("/rw.txt", false));
        Assert.AreEqual(ContentUploadResult.Written, await UploadAsync(store, "/rw.txt", Bytes("new"), appending: false));

        SurlEvent[] expected =
        [
            Changed(StoreChange.MadeReadOnly, "/rw.txt", null),
            Changed(StoreChange.MadeWritable, "/rw.txt", null),
            Changed(StoreChange.Written, "/rw.txt", 3),
        ];
        CollectionAssert.AreEqual(expected, events.Events.ToArray());
    }

    [TestMethod]
    [DataRow("/missing.txt")]
    [DataRow("/folder")]
    [DataRow("/file.txt/")]
    [DataRow("/.surl/lock")]
    [DataRow("/.hidden.txt")]
    public async Task SetFileReadOnlyForTheTest_NoFileThere_IsAbsentAndPublishesNothing(string requestPath)
    {
        var events = new RecordingSurlEventPublisher();
        ContentStore store = await StoreWithFolderAndFileAsync(events);

        Assert.AreEqual(ContentChangeResult.Absent, store.SetFileReadOnlyForTheTest(requestPath, true));
        Assert.IsEmpty(events.Events);
    }

    [TestMethod]
    public async Task SetFileReadOnlyForTheTest_RefusedPath_Throws()
    {
        (ContentStore store, _) = await ReadOnlyFileStoreAsync();

        Assert.ThrowsExactly<ArgumentException>(() => store.SetFileReadOnlyForTheTest("/../ro.txt", true));
    }

    [TestMethod]
    public void SetFileReadOnlyForTheTest_FileSystemThatMarksNoFile_ThrowsNotSupportedAndPublishesNothing()
    {
        var events = new RecordingSurlEventPublisher();
        var fileSystem = new UnitTestInMemoryContentFileSystem();
        fileSystem.AddFile(Path.Join(MemoryRoot, "f.txt"));
        var store = new ContentStore(MemoryRoot, fileSystem, UploadsOn, [], [], events);

        Assert.ThrowsExactly<NotSupportedException>(() => store.SetFileReadOnlyForTheTest("/f.txt", true));
        Assert.IsEmpty(events.Events);
    }

    [TestMethod]
    public async Task MarkFileReadOnly_WritableFile_MarksItAndPublishesOnceEvenWhenAskedAgain()
    {
        var events = new RecordingSurlEventPublisher();
        InMemoryContentFileSystem fileSystem = await KeptFilesAsync();
        var store = new ContentStore(MemoryRoot, fileSystem, UploadsOn, [], [], events);

        Assert.AreEqual(ContentChangeResult.Done, store.MarkFileReadOnly(store.MapRequestPath("/rw.txt")));
        Assert.AreEqual(ContentChangeResult.Done, store.MarkFileReadOnly(store.MapRequestPath("/rw.txt")));
        Assert.AreEqual(ContentChangeResult.Done, store.MarkFileReadOnly(store.MapRequestPath("/ro.txt")));

        Assert.IsTrue(store.IsReadOnlyFile(store.MapRequestPath("/rw.txt")));
        CollectionAssert.AreEqual(new[] { Changed(StoreChange.MadeReadOnly, "/rw.txt", null) }, events.Events.ToArray());
    }

    [TestMethod]
    public async Task MarkFileReadOnly_WithUploadsOff_IsNotPermittedAndMarksNothing()
    {
        InMemoryContentFileSystem fileSystem = await KeptFilesAsync();
        var store = new ContentStore(MemoryRoot, fileSystem, new ContentExposureOptions());

        Assert.AreEqual(ContentChangeResult.NotPermitted, store.MarkFileReadOnly(store.MapRequestPath("/rw.txt")));
        Assert.IsFalse(store.IsReadOnlyFile(store.MapRequestPath("/rw.txt")));
    }

    [TestMethod]
    [DataRow("/missing.txt")]
    [DataRow("/folder")]
    public async Task MarkFileReadOnly_NoFileThere_IsAbsentAndPublishesNothing(string requestPath)
    {
        var events = new RecordingSurlEventPublisher();
        InMemoryContentFileSystem fileSystem = await KeptFilesAsync();
        fileSystem.CreateDirectory(Path.Join(MemoryRoot, "folder"));
        var store = new ContentStore(MemoryRoot, fileSystem, UploadsOn, [], [], events);

        Assert.AreEqual(ContentChangeResult.Absent, store.MarkFileReadOnly(store.MapRequestPath(requestPath)));
        Assert.IsEmpty(events.Events);
    }

    [TestMethod]
    public async Task SeedFileAsync_OverAReadOnlyFile_ReplacesItWithAWritableOne()
    {
        (ContentStore store, _) = await ReadOnlyFileStoreAsync();

        Assert.AreEqual(ContentUploadResult.Written, await store.SeedFileAsync("/ro.txt", Bytes("new"), CancellationToken.None));

        Assert.IsFalse(store.IsReadOnlyFile(store.MapRequestPath("/ro.txt")));
        CollectionAssert.AreEqual("new"u8.ToArray(), await ReadBackAsync(store, "/ro.txt"));
    }

    [TestMethod]
    public async Task SeedFileAsync_TooLargeOverAReadOnlyFile_LeavesItReadOnly()
    {
        InMemoryContentFileSystem fileSystem = await KeptFilesAsync();
        var store = new ContentStore(MemoryRoot, fileSystem, new ContentExposureOptions { MaxUploadBytes = 2 });

        Assert.AreEqual(ContentUploadResult.TooLarge, await store.SeedFileAsync("/ro.txt", Bytes("too big"), CancellationToken.None));

        Assert.IsTrue(fileSystem.IsReadOnlyFile(ReadOnlyPath));
        AssertKept(fileSystem, ReadOnlyPath);
    }

    [TestMethod]
    public async Task SeedFileAsync_FileSystemRefusesTheRenameOverAReadOnlyFile_IsNotPermittedAndLeavesItReadOnly()
    {
        (ContentStore store, InMemoryContentFileSystem fileSystem) = await RefusingStoreAsync("rename");

        Assert.AreEqual(ContentUploadResult.NotPermitted, await store.SeedFileAsync("/ro.txt", Bytes("new"), CancellationToken.None));

        Assert.IsTrue(fileSystem.IsReadOnlyFile(ReadOnlyPath));
        AssertKept(fileSystem, ReadOnlyPath);
        AssertOnlyTheKeptFiles(fileSystem, "ro.txt", "rw.txt");
    }

    [TestMethod]
    public async Task SeedFileAsync_RenameOverAReadOnlyFileFails_ThrowsAndLeavesItReadOnly()
    {
        InMemoryContentFileSystem fileSystem = await KeptFilesAsync();
        var failing = new UnitTestFaultInjectingContentFileSystem(fileSystem) { MoveFailure = new IOException("rename") };
        var store = new ContentStore(MemoryRoot, failing, UploadsOn);

        await Assert.ThrowsExactlyAsync<IOException>(() => store.SeedFileAsync("/ro.txt", Bytes("new"), CancellationToken.None));

        Assert.IsTrue(fileSystem.IsReadOnlyFile(ReadOnlyPath));
        AssertKept(fileSystem, ReadOnlyPath);
        AssertOnlyTheKeptFiles(fileSystem, "ro.txt", "rw.txt");
    }

    [TestMethod]
    public async Task DeleteFileForTheTest_ReadOnlyFile_DeletesIt()
    {
        (ContentStore store, InMemoryContentFileSystem fileSystem) = await ReadOnlyFileStoreAsync();

        Assert.AreEqual(ContentChangeResult.Done, store.DeleteFileForTheTest("/ro.txt"));

        AssertOnlyTheKeptFiles(fileSystem, "rw.txt");
    }

    [TestMethod]
    public async Task RestoreAsync_AfterTheMarksChanged_PutsBackTheSnapshotsMarks()
    {
        (ContentStore store, _) = await ReadOnlyFileStoreAsync();
        store.SetFileReadOnlyForTheTest("/rw.txt", true);
        ContentStoreSnapshot snapshot = await store.TakeSnapshotAsync(null, CancellationToken.None);
        store.SetFileReadOnlyForTheTest("/ro.txt", false);
        store.SetFileReadOnlyForTheTest("/rw.txt", false);

        await store.RestoreAsync(snapshot, CancellationToken.None);

        Assert.IsTrue(store.IsReadOnlyFile(store.MapRequestPath("/ro.txt")));
        Assert.IsTrue(store.IsReadOnlyFile(store.MapRequestPath("/rw.txt")));
    }

    [TestMethod]
    public async Task ResetAsync_AfterTheMarksChanged_ReturnsEachFileToItsConfiguredMark()
    {
        (ContentStore store, _) = await ReadOnlyFileStoreAsync();
        store.SetFileReadOnlyForTheTest("/ro.txt", false);
        store.SetFileReadOnlyForTheTest("/rw.txt", true);

        await store.ResetAsync(null, CancellationToken.None);

        Assert.IsTrue(store.IsReadOnlyFile(store.MapRequestPath("/ro.txt")));
        Assert.IsFalse(store.IsReadOnlyFile(store.MapRequestPath("/rw.txt")));
    }
}
