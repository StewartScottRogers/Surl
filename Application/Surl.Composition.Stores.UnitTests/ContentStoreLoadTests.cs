using System.Text;
using Surl.Content;
using Surl.Protocol.Abstractions;

namespace Surl.Composition.Stores;

/// <summary>
/// The object metadata index loaded through the content store registration's <c>LoadAsync</c> over an
/// <see cref="IStoreFolder"/> (ADR-0200 decision 2, BL-2506): the same entries and failure text as
/// <c>SurlServerComposition.LoadObjectMetadataIndexAsync</c>.
/// </summary>
[TestClass]
public sealed class ContentStoreLoadTests
{
    private static readonly string Root = InMemoryContentFileSystem.RootPath;

    public TestContext TestContext { get; set; } = null!;

    private static string IndexPath => Path.Join(Root, ".surl", "objects", ObjectMetadataIndex.IndexFileName);

    private async Task<InMemoryContentFileSystem> FileSystemWithAnIndexAsync(byte[]? indexBytes)
    {
        var fileSystem = new InMemoryContentFileSystem(TimeProvider.System);
        await using (var stream = fileSystem.CreateFileForAsyncWrite(Path.Join(Root, "x.txt")))
        {
            await stream.WriteAsync("hello"u8.ToArray(), TestContext.CancellationToken);
        }

        var index = new ObjectMetadataIndex(fileSystem, Root, persists: true);
        await index.StoreAsync("x.txt", new ObjectMetadata { CacheControl = "max-age=60" }, TestContext.CancellationToken);
        if (indexBytes is not null)
        {
            await using var stream = fileSystem.CreateFileForAsyncWrite(IndexPath);
            await stream.WriteAsync(indexBytes, TestContext.CancellationToken);
        }

        return fileSystem;
    }

    private static StoreLoadContext ContextOver(InMemoryContentFileSystem fileSystem, bool isDurable) =>
        new(
            ContentFileSystemStoreFolder.ForStore(fileSystem, Root, ObjectMetadataIndex.ObjectsFolderName, isDurable),
            ContentFileSystemStoreFolder.ForStateRoot(fileSystem, Root, isDurable));

    private Task<ObjectMetadataIndex> LoadAsync(StoreLoadContext context, InMemoryContentFileSystem fileSystem) =>
        ContentStoreRegistration.LoadAsync(context, fileSystem, Root, null, TestContext.CancellationToken);

    [TestMethod]
    public async Task LoadAsync_TheIndexFile_YieldsItsEntries()
    {
        var fileSystem = await FileSystemWithAnIndexAsync(null);

        var index = await LoadAsync(ContextOver(fileSystem, isDurable: true), fileSystem);

        Assert.AreEqual(1, index.Count);
        Assert.AreEqual(IndexPath, index.IndexPath);
        var reading = await index.ReadAsync("x.txt", TestContext.CancellationToken);
        Assert.IsNotNull(reading.Properties!.ETag);
    }

    [TestMethod]
    public async Task LoadAsync_NoFile_IsAnEmptyIndex()
    {
        var fileSystem = new InMemoryContentFileSystem(TimeProvider.System);

        var index = await LoadAsync(ContextOver(fileSystem, isDurable: true), fileSystem);

        Assert.AreEqual(0, index.Count);
    }

    [TestMethod]
    public async Task LoadAsync_AMalformedFile_ThrowsStoreLoadExceptionNamingTheFileAndReason()
    {
        var fileSystem = await FileSystemWithAnIndexAsync("not an index"u8.ToArray());

        var exception = await Assert.ThrowsExactlyAsync<StoreLoadException>(
            () => LoadAsync(ContextOver(fileSystem, isDurable: true), fileSystem));

        Assert.AreEqual($"Could not read {IndexPath}: {ObjectMetadataIndex.MalformedIndexReason}", exception.Message);
        Assert.AreEqual(IndexPath, exception.FilePath);
        Assert.AreEqual(ObjectMetadataIndex.MalformedIndexReason, exception.Reason);
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public async Task LoadAsync_AFileThatCannotBeRead_ThrowsStoreLoadExceptionWithTheFailure(bool isAccessDenied)
    {
        Exception failure = isAccessDenied ? new UnauthorizedAccessException("Access is denied.") : new IOException("The disk failed.");
        var context = new StoreLoadContext(new UnreadableFolder(failure, isDurable: true), new UnreadableFolder(failure, isDurable: true));

        var exception = await Assert.ThrowsExactlyAsync<StoreLoadException>(
            () => LoadAsync(context, new InMemoryContentFileSystem(TimeProvider.System)));

        Assert.AreEqual(failure.Message, exception.Reason);
        Assert.AreEqual(Path.Join("somewhere", ObjectMetadataIndex.IndexFileName), exception.FilePath);
    }

    [TestMethod]
    public async Task LoadAsync_ANonDurableFolder_IsAnEmptyIndexAndReadsNoFile()
    {
        var fileSystem = await FileSystemWithAnIndexAsync(null);
        var folder = new UnreadableFolder(new IOException("Must not be read."), isDurable: false);

        var index = await LoadAsync(new StoreLoadContext(folder, folder), fileSystem);

        Assert.AreEqual(0, index.Count);
        Assert.IsNull(index.IndexPath);
    }

    [TestMethod]
    public async Task LoadAsync_NoContext_Throws()
    {
        await Assert.ThrowsExactlyAsync<ArgumentNullException>(
            () => LoadAsync(null!, new InMemoryContentFileSystem(TimeProvider.System)));
    }

    [TestMethod]
    public async Task LoadOwnersAsync_WithoutADataDirectory_KeepsTheOwnersInMemory()
    {
        var content = new ContentStore(Root, new InMemoryContentFileSystem(TimeProvider.System), new ContentExposureOptions());

        Assert.IsNull(await ContentStoreRegistration.LoadOwnersAsync(content, null, TestContext.CancellationToken));
        Assert.IsNull(content.OwnerRecordsPath);
    }

    [TestMethod]
    public async Task LoadOwnersAsync_WithADataDirectory_KeepsTheOwnersInItsSurlFolder()
    {
        var content = new ContentStore(Root, new InMemoryContentFileSystem(TimeProvider.System), new ContentExposureOptions());

        Assert.IsNull(await ContentStoreRegistration.LoadOwnersAsync(content, "data", TestContext.CancellationToken));
        Assert.AreEqual(Path.Join(Root, ".surl", "owners"), content.OwnerRecordsPath);
    }

    [TestMethod]
    public async Task LoadOwnersAsync_AMalformedFile_AnswersTheFileAndReason()
    {
        var fileSystem = new InMemoryContentFileSystem(TimeProvider.System);
        var path = Path.Join(Root, ".surl", "owners");
        fileSystem.CreateDirectory(Path.Join(Root, ".surl"));
        await using (var stream = fileSystem.CreateFileForAsyncWrite(path))
        {
            await stream.WriteAsync("junk"u8.ToArray(), TestContext.CancellationToken);
        }

        var content = new ContentStore(Root, fileSystem, new ContentExposureOptions());

        Assert.AreEqual(
            $"(37) Could not read {path}: {ContentStore.MalformedOwnerRecordsReason}",
            await ContentStoreRegistration.LoadOwnersAsync(content, "data", TestContext.CancellationToken));
    }

    private sealed class UnreadableFolder(Exception failure, bool isDurable) : IStoreFolder
    {
        public bool IsDurable => isDurable;

        public string Description => "somewhere";

        public Task<Stream?> OpenReadAsync(string path, CancellationToken cancellationToken) => throw failure;

        public Task WriteReplacingAsync(string path, ReadOnlyMemory<byte> bytes, CancellationToken cancellationToken) =>
            throw new NotSupportedException();

        public Task DeleteAsync(string path, CancellationToken cancellationToken) => throw new NotSupportedException();

        public Task<IReadOnlyList<string>> ListAsync(string folder, CancellationToken cancellationToken) =>
            throw new NotSupportedException();
    }
}
