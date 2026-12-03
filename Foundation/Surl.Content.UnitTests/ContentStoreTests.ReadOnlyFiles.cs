using System.Text;
using Surl.Protocol.Abstractions;

namespace Surl.Content;

public sealed partial class ContentStoreTests
{
    private static string ReadOnlyPath => Path.Join(MemoryRoot, "ro.txt");

    [TestMethod]
    [DataRow(false, true)]
    [DataRow(true, true)]
    [DataRow(false, false)]
    [DataRow(true, false)]
    public async Task OpenUploadAsync_ReadOnlyFile_IsNotPermittedWithNoSessionAndNoTemporaryFile(bool startsFromExistingBytes, bool createsMissingFile)
    {
        (ContentStore store, InMemoryContentFileSystem fileSystem) = await ReadOnlyFileStoreAsync();
        var opening = new ContentUploadOpening(startsFromExistingBytes, createsMissingFile, RefusesExistingFile: false);

        ContentUploadOpeningOutcome outcome = await store.OpenUploadAsync(store.MapRequestPath("/ro.txt"), opening, CancellationToken.None);

        Assert.AreEqual(new ContentUploadOpeningOutcome(ContentUploadOpeningResult.NotPermitted, null), outcome);
        AssertOnlyTheKeptFiles(fileSystem, "ro.txt", "rw.txt");
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public async Task OpenUploadAsync_ReadOnlyFileAndAnOpeningThatRefusesAnExistingFile_IsExists(bool startsFromExistingBytes)
    {
        (ContentStore store, _) = await ReadOnlyFileStoreAsync();
        var opening = new ContentUploadOpening(startsFromExistingBytes, CreatesMissingFile: true, RefusesExistingFile: true);

        ContentUploadOpeningOutcome outcome = await store.OpenUploadAsync(store.MapRequestPath("/ro.txt"), opening, CancellationToken.None);

        Assert.AreEqual(ContentUploadOpeningResult.Exists, outcome.Result);
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public async Task Upload_ReadOnlyFile_IsNotPermittedWithoutReadingAByteAskingAFaultOrPublishing(bool appending)
    {
        var events = new RecordingSurlEventPublisher();
        var faults = new ScriptedFaultPlan(new FaultRule("f1", FaultKind.OutOfSpace));
        (ContentStore store, InMemoryContentFileSystem fileSystem) = await ReadOnlyFileStoreAsync(events, faults);

        ContentUploadResult result = await UploadAsync(store, "/ro.txt", new UnitTestThrowOnReadStream(new InvalidOperationException("read")), appending);

        Assert.AreEqual(ContentUploadResult.NotPermitted, result);
        Assert.IsEmpty(events.Events);
        AssertKept(fileSystem, ReadOnlyPath);
        AssertOnlyTheKeptFiles(fileSystem, "ro.txt", "rw.txt");
    }

    [TestMethod]
    public async Task CommitAsync_FileMadeReadOnlySinceTheOpen_IsNotPermittedAndKeepsTheTarget()
    {
        var events = new RecordingSurlEventPublisher();
        (ContentStore store, InMemoryContentFileSystem fileSystem) = await ReadOnlyFileStoreAsync(events);
        await using ContentUploadSession session = await OpenedSessionAsync(store, "/rw.txt", Truncate);
        await session.WriteAtAsync(0, "new"u8.ToArray(), CancellationToken.None);
        fileSystem.SetFileReadOnly(Path.Join(MemoryRoot, "rw.txt"), true);

        ContentUploadResult result = await session.CommitAsync(CancellationToken.None);

        Assert.AreEqual(ContentUploadResult.NotPermitted, result);
        Assert.IsEmpty(events.Events);
        AssertKept(fileSystem, Path.Join(MemoryRoot, "rw.txt"));
        AssertOnlyTheKeptFiles(fileSystem, "ro.txt", "rw.txt");
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public async Task Upload_FileMadeReadOnlyWhileTheBytesArrive_IsNotPermittedAndKeepsTheTarget(bool appending)
    {
        var events = new RecordingSurlEventPublisher();
        (ContentStore store, InMemoryContentFileSystem fileSystem) = await ReadOnlyFileStoreAsync(events);
        string target = Path.Join(MemoryRoot, "rw.txt");
        var source = new UnitTestActionOnReadStream("new"u8.ToArray(), () => fileSystem.SetFileReadOnly(target, true));

        ContentUploadResult result = await UploadAsync(store, "/rw.txt", source, appending);

        Assert.AreEqual(ContentUploadResult.NotPermitted, result);
        Assert.IsEmpty(events.Events);
        AssertKept(fileSystem, target);
        AssertOnlyTheKeptFiles(fileSystem, "ro.txt", "rw.txt");
    }

    [TestMethod]
    [DataRow("create")]
    [DataRow("copy")]
    [DataRow("rename")]
    public async Task AppendUploadAsync_FileSystemRefusesAStep_IsNotPermittedAndLeavesNoTemporaryFile(string step)
    {
        (ContentStore store, InMemoryContentFileSystem fileSystem) = await RefusingStoreAsync(step);

        ContentUploadResult result = await store.AppendUploadAsync(store.MapRequestPath("/rw.txt"), Bytes("new"), CancellationToken.None);

        Assert.AreEqual(ContentUploadResult.NotPermitted, result);
        AssertKept(fileSystem, Path.Join(MemoryRoot, "rw.txt"));
        AssertOnlyTheKeptFiles(fileSystem, "ro.txt", "rw.txt");
    }

    [TestMethod]
    [DataRow("create")]
    [DataRow("copy")]
    public async Task OpenUploadAsync_FileSystemRefusesToStage_IsNotPermittedAndLeavesNoTemporaryFile(string step)
    {
        (ContentStore store, InMemoryContentFileSystem fileSystem) = await RefusingStoreAsync(step);

        ContentUploadOpeningOutcome outcome = await store.OpenUploadAsync(store.MapRequestPath("/rw.txt"), StartFromExistingBytes, CancellationToken.None);

        Assert.AreEqual(new ContentUploadOpeningOutcome(ContentUploadOpeningResult.NotPermitted, null), outcome);
        AssertOnlyTheKeptFiles(fileSystem, "ro.txt", "rw.txt");
    }

    [TestMethod]
    public async Task CommitAsync_FileSystemRefusesTheRename_IsNotPermittedAndKeepsTheTarget()
    {
        (ContentStore store, InMemoryContentFileSystem fileSystem) = await RefusingStoreAsync("rename");
        await using ContentUploadSession session = await OpenedSessionAsync(store, "/rw.txt", Truncate);

        ContentUploadResult result = await session.CommitAsync(CancellationToken.None);

        Assert.AreEqual(ContentUploadResult.NotPermitted, result);
        AssertKept(fileSystem, Path.Join(MemoryRoot, "rw.txt"));
        AssertOnlyTheKeptFiles(fileSystem, "ro.txt", "rw.txt");
    }

    [TestMethod]
    public async Task WriteUploadAsync_SourceThrowsUnauthorizedAccess_GoesOnAndLeavesNoTemporaryFile()
    {
        (ContentStore store, InMemoryContentFileSystem fileSystem) = await ReadOnlyFileStoreAsync();
        var source = new UnitTestThrowOnReadStream(new UnauthorizedAccessException("the source"));

        await Assert.ThrowsExactlyAsync<UnauthorizedAccessException>(() => store.WriteUploadAsync(store.MapRequestPath("/rw.txt"), source, CancellationToken.None));

        AssertOnlyTheKeptFiles(fileSystem, "ro.txt", "rw.txt");
    }

    [TestMethod]
    public async Task AppendUploadAsync_CopyAndTheTemporaryFilesCloseBothFail_StillDeletesTheTemporaryFile()
    {
        InMemoryContentFileSystem fileSystem = await KeptFilesAsync();
        var failing = new UnitTestFaultInjectingContentFileSystem(fileSystem)
        {
            OpenForReadFailure = new IOException("the copy"),
            CloseOfCreatedFileFailure = new IOException("the close"),
        };
        var store = new ContentStore(MemoryRoot, failing, UploadsOn);

        IOException thrown = await Assert.ThrowsExactlyAsync<IOException>(() => store.AppendUploadAsync(store.MapRequestPath("/rw.txt"), Bytes("new"), CancellationToken.None));

        Assert.AreEqual("the close", thrown.Message);
        AssertOnlyTheKeptFiles(fileSystem, "ro.txt", "rw.txt");
    }

    [TestMethod]
    public async Task DeleteFile_ReadOnlyFile_IsNotPermittedAndKeepsIt()
    {
        (ContentStore store, InMemoryContentFileSystem fileSystem) = await ReadOnlyFileStoreAsync();

        Assert.AreEqual(ContentChangeResult.NotPermitted, store.DeleteFile(store.MapRequestPath("/ro.txt")));
        AssertKept(fileSystem, ReadOnlyPath);
    }

    [TestMethod]
    public async Task RenameEntry_OntoAReadOnlyFile_IsNotPermittedAndWithoutReplacingIsExists()
    {
        (ContentStore store, InMemoryContentFileSystem fileSystem) = await ReadOnlyFileStoreAsync();

        Assert.AreEqual(ContentChangeResult.NotPermitted, store.RenameEntry(store.MapRequestPath("/rw.txt"), store.MapRequestPath("/ro.txt")));
        Assert.AreEqual(ContentChangeResult.Exists, store.RenameEntryWithoutReplacing(store.MapRequestPath("/rw.txt"), store.MapRequestPath("/ro.txt")));
        AssertKept(fileSystem, ReadOnlyPath);
        AssertOnlyTheKeptFiles(fileSystem, "ro.txt", "rw.txt");
    }

    [TestMethod]
    public async Task RenameEntry_OfAReadOnlyFile_RenamesItAndItStaysReadOnly()
    {
        (ContentStore store, _) = await ReadOnlyFileStoreAsync();

        Assert.AreEqual(ContentChangeResult.Done, store.RenameEntry(store.MapRequestPath("/ro.txt"), store.MapRequestPath("/moved.txt")));
        Assert.IsTrue(store.IsReadOnlyFile(store.MapRequestPath("/moved.txt")));
    }

    [TestMethod]
    public async Task RenameEntry_CaseOnlyRenameOfAReadOnlyFileOnACaseInsensitiveDisk_IsDoneAndItStaysReadOnly()
    {
        var inner = new InMemoryContentFileSystem(TimeProvider.System);
        var disk = new UnitTestCaseInsensitiveContentFileSystem(inner);
        disk.CreateDirectory(MemoryRoot);
        await using (Stream file = disk.CreateFileForAsyncWrite(Path.Join(MemoryRoot, "ro.txt")))
        {
            await file.WriteAsync("kept"u8.ToArray());
        }

        inner.SetFileReadOnly(Path.Join(MemoryRoot, "ro.txt").ToLowerInvariant(), true);
        var store = new ContentStore(MemoryRoot, disk, UploadsOn, [], []);

        Assert.AreEqual(ContentChangeResult.Done, store.RenameEntry(store.MapRequestPath("/ro.txt"), store.MapRequestPath("/RO.txt")));
        Assert.IsTrue(store.IsReadOnlyFile(store.MapRequestPath("/RO.txt")));
    }

    [TestMethod]
    public async Task RenameEntry_OntoADifferentlyCasedReadOnlyFileOnACaseSensitiveDisk_IsNotPermitted()
    {
        (ContentStore store, InMemoryContentFileSystem fileSystem) = await ReadOnlyFileStoreAsync();
        await using (Stream file = fileSystem.CreateFileForAsyncWrite(Path.Join(MemoryRoot, "RO.txt")))
        {
            await file.WriteAsync("other"u8.ToArray());
        }

        fileSystem.SetFileReadOnly(Path.Join(MemoryRoot, "RO.txt"), true);

        Assert.AreEqual(ContentChangeResult.NotPermitted, store.RenameEntry(store.MapRequestPath("/ro.txt"), store.MapRequestPath("/RO.txt")));
    }

    [TestMethod]
    public async Task IsReadOnlyFile_ReadOnlyFile_IsTrue()
    {
        (ContentStore store, _) = await ReadOnlyFileStoreAsync();

        Assert.IsTrue(store.IsReadOnlyFile(store.MapRequestPath("/ro.txt")));
    }

    [TestMethod]
    public async Task IsReadOnlyFile_WritableFile_IsFalse()
    {
        (ContentStore store, _) = await ReadOnlyFileStoreAsync();

        Assert.IsFalse(store.IsReadOnlyFile(store.MapRequestPath("/rw.txt")));
    }

    [TestMethod]
    [DataRow("/missing.txt")]
    [DataRow("/")]
    [DataRow("/ro.txt/")]
    [DataRow("/.surl/state")]
    [DataRow("/.hidden")]
    public async Task IsReadOnlyFile_MissingFileDirectoryOrPathAnsweredAsAbsent_IsFalse(string requestPath)
    {
        (ContentStore store, InMemoryContentFileSystem fileSystem) = await ReadOnlyFileStoreAsync();
        fileSystem.CreateDirectory(Path.Join(MemoryRoot, ".surl"));
        foreach (string hidden in new[] { Path.Join(MemoryRoot, ".surl", "state"), Path.Join(MemoryRoot, ".hidden") })
        {
            fileSystem.CreateFileForAsyncWrite(hidden).Dispose();
            fileSystem.SetFileReadOnly(hidden, true);
        }

        Assert.IsFalse(store.IsReadOnlyFile(store.MapRequestPath(requestPath)));
    }

    [TestMethod]
    public async Task IsReadOnlyFile_RefusedMapping_IsFalse()
    {
        (ContentStore store, _) = await ReadOnlyFileStoreAsync();
        ContentPathMapping mapping = store.MapRequestPath("/../ro.txt");

        Assert.IsFalse(mapping.IsMapped);
        Assert.IsFalse(store.IsReadOnlyFile(mapping));
    }

    [TestMethod]
    public async Task IsReadOnlyFile_NullMapping_Throws()
    {
        (ContentStore store, _) = await ReadOnlyFileStoreAsync();

        Assert.ThrowsExactly<ArgumentNullException>(() => store.IsReadOnlyFile(null!));
    }

    private static Task<ContentUploadResult> UploadAsync(ContentStore store, string requestPath, Stream source, bool appending) =>
        appending
            ? store.AppendUploadAsync(store.MapRequestPath(requestPath), source, CancellationToken.None)
            : store.WriteUploadAsync(store.MapRequestPath(requestPath), source, CancellationToken.None);

    // An in-memory store holding "kept" in the read-only ro.txt and the writable rw.txt.
    private static async Task<(ContentStore Store, InMemoryContentFileSystem FileSystem)> ReadOnlyFileStoreAsync(
        ISurlEventPublisher? events = null, IFaultPlan? faults = null)
    {
        InMemoryContentFileSystem fileSystem = await KeptFilesAsync();
        return (new ContentStore(MemoryRoot, fileSystem, UploadsOn, [], [], events, faults), fileSystem);
    }

    // As ReadOnlyFileStoreAsync, over a seam that throws UnauthorizedAccessException at one step.
    private static async Task<(ContentStore Store, InMemoryContentFileSystem FileSystem)> RefusingStoreAsync(string step)
    {
        InMemoryContentFileSystem fileSystem = await KeptFilesAsync();
        var refusal = new UnauthorizedAccessException(step);
        var refusing = new UnitTestFaultInjectingContentFileSystem(fileSystem)
        {
            CreateFailure = step == "create" ? refusal : null,
            OpenForReadFailure = step == "copy" ? refusal : null,
            MoveFailure = step == "rename" ? refusal : null,
        };
        return (new ContentStore(MemoryRoot, refusing, UploadsOn), fileSystem);
    }

    private static async Task<InMemoryContentFileSystem> KeptFilesAsync()
    {
        var fileSystem = new InMemoryContentFileSystem(TimeProvider.System);
        foreach (string name in new[] { "ro.txt", "rw.txt" })
        {
            await using Stream file = fileSystem.CreateFileForAsyncWrite(Path.Join(MemoryRoot, name));
            await file.WriteAsync("kept"u8.ToArray());
        }

        fileSystem.SetFileReadOnly(ReadOnlyPath, true);
        return fileSystem;
    }

    private static void AssertKept(InMemoryContentFileSystem fileSystem, string path)
    {
        using var reader = new StreamReader(fileSystem.OpenFileForAsyncRead(path), Encoding.ASCII);
        Assert.AreEqual("kept", reader.ReadToEnd());
    }

    private static void AssertOnlyTheKeptFiles(InMemoryContentFileSystem fileSystem, params string[] names) =>
        CollectionAssert.AreEquivalent(names, fileSystem.EnumerateDirectoryEntryNames(MemoryRoot).ToArray());
}
