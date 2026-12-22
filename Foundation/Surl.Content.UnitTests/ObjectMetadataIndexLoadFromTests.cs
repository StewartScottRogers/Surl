namespace Surl.Content;

/// <summary>The object metadata index loaded from bytes read by some other means (ADR-0200 decision 2, BL-2506).</summary>
[TestClass]
public sealed class ObjectMetadataIndexLoadFromTests
{
    private static readonly string Root = InMemoryContentFileSystem.RootPath;

    public TestContext TestContext { get; set; } = null!;

    private static async Task<InMemoryContentFileSystem> FileSystemHoldingAsync(string name, CancellationToken cancellationToken)
    {
        var fileSystem = new InMemoryContentFileSystem(TimeProvider.System);
        await using var stream = fileSystem.CreateFileForAsyncWrite(Path.Join(Root, name));
        await stream.WriteAsync("hello"u8.ToArray(), cancellationToken);
        return fileSystem;
    }

    [TestMethod]
    public async Task LoadFromAsync_TheBytesAnIndexWrote_ReadsTheSameMetadataBack()
    {
        var fileSystem = await FileSystemHoldingAsync("x.txt", TestContext.CancellationToken);
        var writer = new ObjectMetadataIndex(fileSystem, Root, persists: true);
        await writer.StoreAsync("x.txt", new ObjectMetadata { CacheControl = "max-age=60" }, TestContext.CancellationToken);
        await using var written = fileSystem.OpenFileForAsyncRead(writer.IndexPath!);
        var reader = new ObjectMetadataIndex(fileSystem, Root, persists: true);

        await reader.LoadFromAsync(written, TestContext.CancellationToken);

        Assert.AreEqual(1, reader.Count);
        var reading = await reader.ReadAsync("x.txt", TestContext.CancellationToken);
        Assert.AreEqual("max-age=60", reading.Properties!.CacheControl);
    }

    [TestMethod]
    public async Task LoadFromAsync_NoSource_ReplacesWhatIsHeldWithNothing()
    {
        var fileSystem = await FileSystemHoldingAsync("x.txt", TestContext.CancellationToken);
        var index = new ObjectMetadataIndex(fileSystem, Root, persists: true);
        await index.StoreAsync("x.txt", new ObjectMetadata { CacheControl = "max-age=60" }, TestContext.CancellationToken);

        await index.LoadFromAsync(null, TestContext.CancellationToken);

        Assert.AreEqual(0, index.Count);
    }

    [TestMethod]
    public async Task LoadFromAsync_BytesThatAreNotAnIndex_ThrowsTheMalformedReasonAndTheIndexPath()
    {
        var index = new ObjectMetadataIndex(new InMemoryContentFileSystem(TimeProvider.System), Root, persists: true);
        using var garbage = new MemoryStream("not an index"u8.ToArray());

        var exception = await Assert.ThrowsExactlyAsync<ObjectMetadataIndexLoadException>(
            () => index.LoadFromAsync(garbage, TestContext.CancellationToken));

        Assert.AreEqual(ObjectMetadataIndex.MalformedIndexReason, exception.Message);
        Assert.AreEqual(index.IndexPath, exception.FilePath);
    }

    [TestMethod]
    public async Task LoadFromAsync_AnIndexHeldInMemoryOnly_ReadsNothing()
    {
        var index = new ObjectMetadataIndex(new InMemoryContentFileSystem(TimeProvider.System), Root, persists: false);
        await using var unreadable = new UnreadableStream();

        await index.LoadFromAsync(unreadable, TestContext.CancellationToken);

        Assert.AreEqual(0, index.Count);
    }

    private sealed class UnreadableStream : MemoryStream
    {
        public override Task CopyToAsync(Stream destination, int bufferSize, CancellationToken cancellationToken) =>
            throw new InvalidOperationException("Nothing may be read.");
    }
}
