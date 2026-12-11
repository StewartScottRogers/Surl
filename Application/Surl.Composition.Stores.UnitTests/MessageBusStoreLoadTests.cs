using System.Text;
using Surl.Content;
using Surl.MessageBus;
using Surl.Protocol.Abstractions;

namespace Surl.Composition.Stores;

/// <summary>
/// <c>MessageBusStoreRegistration.LoadAsync</c> loads the bus through the <see cref="IStoreFolder"/> seam from the
/// files the load from disk reads, with the same contents and the same refusal (ADR-0200 decision 2, BL-2508).
/// </summary>
[TestClass]
public sealed class MessageBusStoreLoadTests
{
    public TestContext TestContext { get; set; } = null!;

    private CancellationToken Token => TestContext.CancellationToken;

    private static string SurlPath => Path.Join(InMemoryContentFileSystem.RootPath, ".surl");

    private static readonly MessageBusConfiguration DurableOrders = new() { Queues = [new DeclaredQueue("orders", durable: true)] };

    private static MessageBus.MessageBus NewBus(MessageBusConfiguration? configuration = null) =>
        new(TimeProvider.System, configuration: configuration);

    private static MessageBusFiles FilesOver(InMemoryContentFileSystem fileSystem) => new(fileSystem, SurlPath);

    private static StoreLoadContext ContextOver(InMemoryContentFileSystem fileSystem, bool isDurable = true) => new(
        ContentFileSystemStoreFolder.ForStore(fileSystem, InMemoryContentFileSystem.RootPath, "bus", isDurable),
        ContentFileSystemStoreFolder.ForStateRoot(fileSystem, InMemoryContentFileSystem.RootPath, isDurable));

    // Folders that are not the content file system's own, which the bus is copied out of and written back through.
    private static StoreLoadContext ForeignContextOver(InMemoryContentFileSystem fileSystem)
    {
        var context = ContextOver(fileSystem);
        return new(new ForwardingStoreFolder(context.Folder), new ForwardingStoreFolder(context.StateRoot));
    }

    private static async Task WriteAsync(InMemoryContentFileSystem fileSystem, string path, byte[] bytes, CancellationToken token)
    {
        fileSystem.CreateDirectory(Path.GetDirectoryName(path)!);
        await using var stream = fileSystem.CreateFileForAsyncWrite(path);
        await stream.WriteAsync(bytes, token);
    }

    private async Task<InMemoryContentFileSystem> FileSystemHoldingASavedBusAsync()
    {
        var fileSystem = new InMemoryContentFileSystem(TimeProvider.System);
        var saved = NewBus(DurableOrders);
        await saved.LoadAsync(FilesOver(fileSystem), Token);
        _ = saved.SeedPublish(new BusMessage("a/b", "kept"u8.ToArray()) { Retain = true });
        _ = saved.SeedPublish(new BusMessage("c/d", "logged"u8.ToArray()));
        _ = saved.SeedEnqueue("orders", new BusMessage("orders", "one"u8.ToArray()));
        _ = saved.SeedEnqueue("orders", new BusMessage("orders", "two"u8.ToArray()));
        _ = await saved.SaveChangesAsync(Token);
        return fileSystem;
    }

    private static string Text(ReadOnlyMemory<byte> bytes) => Encoding.UTF8.GetString(bytes.Span);

    private static List<string> Describe(MessageBus.MessageBus bus)
    {
        var lines = new List<string>();
        foreach (var topic in bus.GetLogTopics())
        {
            lines.Add($"retained {topic} {(bus.GetRetainedMessage(topic) is { } retained ? Text(retained.Payload) : "-")}");
            lines.AddRange(bus.ReadLog(topic, 0, 1_000_000).Records.Select(record => $"log {topic} {record.Offset} {Text(record.Message.Payload)}"));
        }

        var browsed = bus.BrowseQueue("orders");
        lines.Add($"queue {browsed.Outcome} {browsed.ReadyCount}");
        lines.AddRange(browsed.Messages.Select(message => $"queued {message.Position} {Text(message.Message.Payload)}"));
        return lines;
    }

    [TestMethod]
    public async Task LoadAsync_BusFiles_YieldsTheQueuesLogsAndRetainedMessagesTheOldLoaderYields()
    {
        var fileSystem = await FileSystemHoldingASavedBusAsync();
        var oldBus = NewBus(DurableOrders);
        await oldBus.LoadAsync(FilesOver(fileSystem), Token);
        var newBus = NewBus(DurableOrders);

        await new MessageBusStoreRegistration(newBus, TimeProvider.System).LoadAsync(ForeignContextOver(fileSystem), Token);

        var expected = Describe(oldBus);
        CollectionAssert.AreEqual(expected, Describe(newBus));
        Assert.Contains("retained a/b kept", expected);
        Assert.Contains("log c/d 0 logged", expected);
        Assert.Contains("queued 1 two", expected);
    }

    [TestMethod]
    public async Task LoadAsync_ACopyOutOfAForeignFolder_StampsTheFilesFromTheInstancesClock()
    {
        var fileSystem = await FileSystemHoldingASavedBusAsync();
        var clock = new ReadsCountingTimeProvider();

        await new MessageBusStoreRegistration(NewBus(DurableOrders), clock).LoadAsync(ForeignContextOver(fileSystem), Token);

        Assert.IsGreaterThan(0, clock.Reads);
    }

    private sealed class ReadsCountingTimeProvider : TimeProvider
    {
        public int Reads { get; private set; }

        public override DateTimeOffset GetUtcNow()
        {
            Reads++;
            return new DateTimeOffset(2026, 12, 10, 0, 0, 0, TimeSpan.Zero);
        }
    }

    [TestMethod]
    public async Task LoadAsync_OnlyTheOlderMqttRetainedFile_LoadsItThroughTheStateRootAndWritesNothingThere()
    {
        var fileSystem = new InMemoryContentFileSystem(TimeProvider.System);
        var olderPath = Path.Join(SurlPath, "mqtt", "retained-messages");
        byte[] older = [.. "SURL-MQTT-RETAINED-1\n"u8, 0, 1, (byte)'t', 0, 0, 0, 2, (byte)'h', (byte)'i'];
        await WriteAsync(fileSystem, olderPath, older, Token);
        var oldBus = NewBus();
        await oldBus.LoadAsync(FilesOver(fileSystem), Token);
        var newFileSystem = new InMemoryContentFileSystem(TimeProvider.System);
        await WriteAsync(newFileSystem, olderPath, older, Token);
        var newBus = NewBus();

        await new MessageBusStoreRegistration(newBus, TimeProvider.System).LoadAsync(ForeignContextOver(newFileSystem), Token);

        Assert.AreEqual("hi", Text(newBus.GetRetainedMessage("t")!.Payload));
        CollectionAssert.AreEqual(Describe(oldBus), Describe(newBus));
        CollectionAssert.AreEqual(
            older, await ReadAsync(newFileSystem, olderPath));
        Assert.AreEqual(ContentEntryKind.File, newFileSystem.GetEntryKind(Path.Join(SurlPath, "bus", "retained")));
        Assert.AreEqual(
            ContentEntryKind.None,
            newFileSystem.GetEntryKind(Path.Join(SurlPath, "mqtt", "retained")));
    }

    [TestMethod]
    public async Task LoadAsync_AStateRootThatIsNotDurable_ReadsNothing()
    {
        var fileSystem = await FileSystemHoldingASavedBusAsync();
        var bus = NewBus(DurableOrders);

        await new MessageBusStoreRegistration(bus, TimeProvider.System).LoadAsync(ContextOver(fileSystem, isDurable: false), Token);

        Assert.AreEqual(0, bus.GetLogTopics().Count);
    }

    [TestMethod]
    public async Task LoadAsync_AFolderOnTheContentFileSystem_SavesLaterPublishesToItsFiles()
    {
        var fileSystem = new InMemoryContentFileSystem(TimeProvider.System);
        var bus = NewBus();
        await new MessageBusStoreRegistration(bus, TimeProvider.System).LoadAsync(ContextOver(fileSystem), Token);

        _ = bus.SeedPublish(new BusMessage("a/b", "kept"u8.ToArray()) { Retain = true });
        _ = await bus.SaveChangesAsync(Token);

        Assert.AreEqual(ContentEntryKind.File, fileSystem.GetEntryKind(Path.Join(SurlPath, "bus", "retained")));
    }

    [TestMethod]
    public async Task LoadAsync_NoFilesAtAll_LeavesTheBusEmptyAndWritesNothing()
    {
        var fileSystem = new InMemoryContentFileSystem(TimeProvider.System);
        var bus = NewBus();

        await new MessageBusStoreRegistration(bus, TimeProvider.System).LoadAsync(ContextOver(fileSystem), Token);

        Assert.AreEqual(0, bus.GetLogTopics().Count);
        Assert.AreEqual(ContentEntryKind.None, fileSystem.GetEntryKind(Path.Join(SurlPath, "bus")));
    }

    [TestMethod]
    public async Task LoadAsync_AMalformedBusFile_ThrowsStoreLoadExceptionWithTheOldFileAndReason()
    {
        var fileSystem = new InMemoryContentFileSystem(TimeProvider.System);
        await WriteAsync(fileSystem, Path.Join(SurlPath, "bus", "retained"), "garbage"u8.ToArray(), Token);
        var oldFailure = await Assert.ThrowsExactlyAsync<MessageBusLoadException>(
            async () => await NewBus().LoadAsync(FilesOver(fileSystem), Token));

        var failure = await Assert.ThrowsExactlyAsync<StoreLoadException>(
            async () => await new MessageBusStoreRegistration(NewBus(), TimeProvider.System).LoadAsync(ForeignContextOver(fileSystem), Token));

        Assert.AreEqual(oldFailure.FilePath, failure.FilePath);
        Assert.AreEqual(oldFailure.Message, failure.Reason);
        Assert.AreEqual(MessageBusFiles.MalformedFileReason, failure.Reason);
    }

    [TestMethod]
    public async Task LoadAsync_AMalformedBusFileInAFolderOnTheContentFileSystem_ThrowsStoreLoadExceptionNamingTheFile()
    {
        var fileSystem = new InMemoryContentFileSystem(TimeProvider.System);
        await WriteAsync(fileSystem, Path.Join(SurlPath, "bus", "retained"), "garbage"u8.ToArray(), Token);

        var failure = await Assert.ThrowsExactlyAsync<StoreLoadException>(
            async () => await new MessageBusStoreRegistration(NewBus(), TimeProvider.System).LoadAsync(ContextOver(fileSystem), Token));

        Assert.AreEqual(Path.Join(SurlPath, "bus", "retained"), failure.FilePath);
        Assert.AreEqual(MessageBusFiles.MalformedFileReason, failure.Reason);
    }

    [TestMethod]
    public async Task LoadAsync_AQueueIndexNamingAMissingMessageFile_NamesThatFileAsTheOldLoaderDoes()
    {
        var fileSystem = await FileSystemHoldingASavedBusAsync();
        var messagesFolder = Path.Join(SurlPath, "bus", "queues", "messages");
        foreach (var name in fileSystem.EnumerateDirectoryEntryNames(messagesFolder).ToList())
        {
            fileSystem.DeleteFile(Path.Join(messagesFolder, name));
        }

        var oldFailure = await Assert.ThrowsExactlyAsync<MessageBusLoadException>(
            async () => await NewBus(DurableOrders).LoadAsync(FilesOver(fileSystem), Token));
        var failure = await Assert.ThrowsExactlyAsync<StoreLoadException>(
            async () => await new MessageBusStoreRegistration(NewBus(DurableOrders), TimeProvider.System).LoadAsync(ForeignContextOver(fileSystem), Token));

        Assert.AreEqual(oldFailure.FilePath, failure.FilePath);
        Assert.AreEqual(MessageBusFiles.MissingQueueMessageFileReason, failure.Reason);
    }

    [TestMethod]
    public async Task LoadAsync_AFolderThatCannotBeListed_ThrowsStoreLoadExceptionNamingTheFolder()
    {
        var folder = new FailingFolder { FailListing = true };

        var failure = await Assert.ThrowsExactlyAsync<StoreLoadException>(
            async () => await new MessageBusStoreRegistration(NewBus(), TimeProvider.System).LoadAsync(new(folder, new FailingFolder()), Token));

        Assert.AreEqual("the bus folder", failure.FilePath);
        Assert.AreEqual("listing failed", failure.Reason);
    }

    [TestMethod]
    public async Task LoadAsync_AFileThatCannotBeRead_ThrowsStoreLoadExceptionNamingTheFile()
    {
        var folder = new FailingFolder { FailReading = true };
        await folder.Inner.WriteReplacingAsync("retained", new byte[] { 1 }, Token);

        var failure = await Assert.ThrowsExactlyAsync<StoreLoadException>(
            async () => await new MessageBusStoreRegistration(NewBus(), TimeProvider.System).LoadAsync(new(folder, new FailingFolder()), Token));

        Assert.AreEqual(Path.Join("the bus folder", "retained"), failure.FilePath);
        Assert.AreEqual("reading failed", failure.Reason);
    }

    [TestMethod]
    public async Task LoadAsync_AFailedWriteBackOfWhatTheLoadChanged_EndsNothing()
    {
        var older = new FailingFolder();
        await older.Inner.WriteReplacingAsync(
            "mqtt/retained-messages", (byte[])[.. "SURL-MQTT-RETAINED-1\n"u8, 0, 1, (byte)'t', 0, 0, 0, 2, (byte)'h', (byte)'i'], Token);
        var bus = NewBus();

        await new MessageBusStoreRegistration(bus, TimeProvider.System).LoadAsync(new(new FailingFolder { FailWriting = true }, older), Token);

        Assert.AreEqual("hi", Text(bus.GetRetainedMessage("t")!.Payload));
    }

    [TestMethod]
    public async Task LoadAsync_ANullContext_Throws()
    {
        _ = await Assert.ThrowsExactlyAsync<ArgumentNullException>(
            async () => await new MessageBusStoreRegistration(NewBus(), TimeProvider.System).LoadAsync(null!, Token));
    }

    private static async Task<byte[]> ReadAsync(InMemoryContentFileSystem fileSystem, string path)
    {
        await using var stream = fileSystem.OpenFileForAsyncRead(path);
        using var bytes = new MemoryStream();
        await stream.CopyToAsync(bytes);
        return bytes.ToArray();
    }

    private sealed class FailingFolder : IStoreFolder
    {
        public InMemoryStoreFolder Inner { get; } = new("the bus folder");

        public bool FailListing { get; init; }

        public bool FailReading { get; init; }

        public bool FailWriting { get; init; }

        public bool IsDurable => false;

        public string Description => "the bus folder";

        public Task<Stream?> OpenReadAsync(string path, CancellationToken cancellationToken) =>
            FailReading ? throw new IOException("reading failed") : Inner.OpenReadAsync(path, cancellationToken);

        public Task WriteReplacingAsync(string path, ReadOnlyMemory<byte> bytes, CancellationToken cancellationToken) =>
            FailWriting ? throw new IOException("writing failed") : Inner.WriteReplacingAsync(path, bytes, cancellationToken);

        public Task DeleteAsync(string path, CancellationToken cancellationToken) => Inner.DeleteAsync(path, cancellationToken);

        public Task<IReadOnlyList<string>> ListAsync(string folder, CancellationToken cancellationToken) =>
            FailListing ? throw new IOException("listing failed") : Inner.ListAsync(folder, cancellationToken);
    }
}
