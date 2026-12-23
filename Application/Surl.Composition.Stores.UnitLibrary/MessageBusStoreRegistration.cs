using Surl.Content;
using Surl.MessageBus;
using Surl.Protocol.Abstractions;

namespace Surl.Composition.Stores;

/// <summary>
/// The message bus as an <see cref="ISurlStore"/> (ADR-0200 decisions 2 and 5, ADR-0124 decision 3): its reset,
/// snapshot and restore, and the seed, read and list operations it describes as data (<c>publish</c>,
/// <c>enqueue</c>, <c>browse_queue</c>, <c>read_retained</c> and <c>read_log</c>). <c>ComposedStores</c>
/// forwards its typed bus members here, so the typed member and the generic call give one result.
/// </summary>
/// <param name="bus">The bus every messaging server of the instance shares.</param>
/// <param name="timeProvider">The instance's clock, which stamps the in-memory copy the bus is loaded from (BL-2537).</param>
public sealed class MessageBusStoreRegistration(MessageBus.MessageBus bus, TimeProvider timeProvider) : ISurlStore
{
    private const int DefaultPageSize = 100;
    private const int FirstPosition = -1;
    private const long MaxCopiedBytes = 1L << 40;
    private const string OlderRetainedPath = "mqtt/retained-messages";

    private StoreOperation[]? operations;

    /// <summary>The message bus this store resets and snapshots.</summary>
    public MessageBus.MessageBus Bus => bus;

    /// <inheritdoc />
    public StoreName Name => StoreName.Bus;

    /// <inheritdoc />
    public IReadOnlyList<StoreName> Dependencies { get; } = BuiltInStoreOrder.Before(StoreName.Bus);

    /// <inheritdoc />
    public IReadOnlyList<StoreName> LoadsAfter { get; } = [];

    /// <inheritdoc />
    public IReadOnlyList<StoreAgreement> Agreements { get; } = [];

    /// <inheritdoc />
    public string? FolderName => null;

    /// <inheritdoc />
    public IReadOnlyList<StoreOperation> Operations => operations ??= DescribeOperations();

    /// <inheritdoc />
    public Task ResetAsync(CancellationToken cancellationToken)
    {
        bus.Reset();
        return Task.CompletedTask;
    }

    /// <inheritdoc />
    public Task<StoreSnapshot> TakeSnapshotAsync(long remainingBytes, CancellationToken cancellationToken)
    {
        var snapshot = bus.TakeSnapshot(remainingBytes);
        return Task.FromResult(new StoreSnapshot(snapshot.ByteCount, _ =>
        {
            bus.Restore(snapshot);
            return Task.CompletedTask;
        }));
    }

    /// <inheritdoc />
    /// <remarks>
    /// Loads the bus's own files from the context's folder (<c>.surl/bus</c>) and, when there is no <c>retained</c>
    /// file there, the older <c>.surl/mqtt/retained-messages</c> read through the read-only state root (ADR-0100
    /// decision 3.5, ADR-0200 decision 2). The files are read through the folder into an in-memory copy the bus is
    /// loaded from, exactly as <see cref="MessageBusFiles"/> reads a disk, and what the load itself changed (the
    /// migrated <c>retained</c> file, a retained topic's empty log) is written back through the folder; a failed
    /// write ends nothing, as in the load from disk. When the state root is on the content file system the bus is
    /// loaded over its files in place instead, so its later saves reach them (nothing is read when it is not durable).
    /// </remarks>
    /// <exception cref="StoreLoadException">A file cannot be read or is malformed; its file is where the load from
    /// disk names it and its reason is that load's.</exception>
    public async Task LoadAsync(StoreLoadContext context, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(context);
        if (context.StateRoot is ContentFileSystemStoreFolder stateRoot)
        {
            await LoadInPlaceAsync(stateRoot, cancellationToken);
            return;
        }

        var memory = new InMemoryContentFileSystem(timeProvider, MaxCopiedBytes);
        var virtualSurlPath = Path.Join(InMemoryContentFileSystem.RootPath, ".surl");
        var virtualBusPath = Path.Join(virtualSurlPath, MessageBusFiles.StateFolderName);
        var read = new Dictionary<string, byte[]>(StringComparer.Ordinal);
        await CopyFolderAsync(context.Folder, string.Empty, memory, virtualBusPath, read, cancellationToken);
        await CopyOlderRetainedFileAsync(context.StateRoot, memory, virtualSurlPath, cancellationToken);
        try
        {
            await bus.LoadAsync(new MessageBusFiles(memory, virtualSurlPath), cancellationToken);
        }
        catch (MessageBusLoadException failure)
        {
            throw new StoreLoadException(RealPathOf(failure.FilePath, virtualSurlPath, context.StateRoot), failure.Message);
        }

        if (memory.GetEntryKind(virtualBusPath) == ContentEntryKind.Directory)
        {
            await WriteChangesBackAsync(context.Folder, memory, virtualBusPath, string.Empty, read, cancellationToken);
        }
    }

    // The bus's own files are the state root's, so every later save reaches --directory; nothing is read without one.
    private async Task LoadInPlaceAsync(ContentFileSystemStoreFolder stateRoot, CancellationToken cancellationToken)
    {
        if (!stateRoot.IsDurable)
        {
            return;
        }

        try
        {
            await bus.LoadAsync(new MessageBusFiles(stateRoot.FileSystem, stateRoot.RootPath), cancellationToken);
        }
        catch (MessageBusLoadException failure)
        {
            throw new StoreLoadException(failure.FilePath, failure.Message);
        }
    }

    /// <inheritdoc />
    public Task SaveAsync(IStoreFolder folder, CancellationToken cancellationToken) => Task.CompletedTask;

    /// <summary>Publishes a message as <see cref="MessageBus.MessageBus.SeedPublish"/> does, then saves the bus.</summary>
    /// <param name="message">The message.</param>
    /// <param name="cancellationToken">Not observed: the bus has taken the message, so it is saved all the same (BL-2967).</param>
    /// <returns>The publish's outcome.</returns>
    /// <exception cref="IOException">The bus is on disk and a file cannot be written.</exception>
    public async Task<BusPublishResult> SeedPublishAsync(BusMessage message, CancellationToken cancellationToken)
    {
        var result = bus.SeedPublish(message);
        await SaveBusAsync();
        return result;
    }

    /// <summary>Puts a message into a queue as <see cref="MessageBus.MessageBus.SeedEnqueue"/> does, then saves the bus.</summary>
    /// <param name="queueName">The queue's name.</param>
    /// <param name="message">The message.</param>
    /// <param name="cancellationToken">Not observed: the bus has taken the message, so it is saved all the same (BL-2967).</param>
    /// <returns>The outcome, such as <see cref="MessageBusOutcome.UnknownQueue"/>.</returns>
    /// <exception cref="IOException">The bus is on disk and a file cannot be written.</exception>
    public async Task<MessageBusOutcome> SeedEnqueueAsync(string queueName, BusMessage message, CancellationToken cancellationToken)
    {
        var outcome = bus.SeedEnqueue(queueName, message);
        await SaveBusAsync();
        return outcome;
    }

    /// <summary>Lists a queue's ready messages without consuming any (ADR-0164, decisions 1 to 3).</summary>
    /// <param name="queueName">The queue's name.</param>
    /// <param name="afterPosition">The position of the last message seen; -1 starts at the first.</param>
    /// <param name="limit">The most messages to return, 1 to 1000.</param>
    /// <returns>The page, or why there is none.</returns>
    public ComposedReadResult<ComposedQueuePage> BrowseQueue(string queueName, int afterPosition, int limit)
    {
        ArgumentNullException.ThrowIfNull(queueName);
        if (limit is < 1 or > 1000 || afterPosition < FirstPosition)
        {
            return ComposedReadResult<ComposedQueuePage>.Failed(ComposedReadOutcome.Refused, "The limit must be 1 to 1000 and the position at least -1.");
        }

        var browsed = bus.BrowseQueue(queueName, afterPosition, limit);
        return browsed.Outcome == MessageBusOutcome.Succeeded
            ? ComposedReadResult<ComposedQueuePage>.Of(new(browsed.Messages, browsed.ReadyCount, browsed.InFlightCount, browsed.HasMore))
            : ComposedReadResult<ComposedQueuePage>.Failed(ComposedReadOutcome.NotFound, $"No queue {queueName}.");
    }

    /// <summary>Reads a topic's retained message without dropping it (ADR-0164, decisions 1 to 3).</summary>
    /// <param name="topic">The canonical topic name.</param>
    /// <returns>The message, or not found when the topic has none.</returns>
    public ComposedReadResult<BusMessage> ReadRetainedMessage(string topic)
    {
        ArgumentNullException.ThrowIfNull(topic);
        var retained = bus.GetRetainedMessage(topic);
        return retained is null
            ? ComposedReadResult<BusMessage>.Failed(ComposedReadOutcome.NotFound, $"No retained message on {topic}.")
            : ComposedReadResult<BusMessage>.Of(retained);
    }

    /// <summary>Reads a topic log's records from an offset without moving any offset (ADR-0164, decisions 1 to 3).</summary>
    /// <param name="topic">The canonical topic name.</param>
    /// <param name="fromOffset">The offset of the first record to read.</param>
    /// <param name="limit">The most records to return, 1 to 1000.</param>
    /// <returns>The page, or why there is none.</returns>
    public ComposedReadResult<ComposedLogPage> ReadLog(string topic, long fromOffset, int limit)
    {
        ArgumentNullException.ThrowIfNull(topic);
        if (limit is < 1 or > 1000)
        {
            return ComposedReadResult<ComposedLogPage>.Failed(ComposedReadOutcome.Refused, "The limit must be 1 to 1000.");
        }

        if (!bus.GetLogTopics().Contains(topic))
        {
            return ComposedReadResult<ComposedLogPage>.Failed(ComposedReadOutcome.NotFound, $"No log for topic {topic}.");
        }

        var read = bus.ReadLog(topic, fromOffset, StoreReadLimit.MaxReadBytes);
        if (read.Outcome != MessageBusOutcome.Succeeded)
        {
            return ComposedReadResult<ComposedLogPage>.Failed(ComposedReadOutcome.Refused, $"Offset {fromOffset} is outside the log, which holds {read.LogStartOffset} to {read.HighWatermark}.");
        }

        var records = read.Records.Take(limit).ToList();
        var next = fromOffset + records.Count;
        return ComposedReadResult<ComposedLogPage>.Of(new(records, next, read.HighWatermark, next < read.HighWatermark));
    }

    private StoreOperation[] DescribeOperations()
    {
        return
        [
            new("publish", StoreOperationKind.Seed, "Publishes a message on a topic, as a broker client would, and saves the bus.",
                [Topic("The canonical topic name."), Payload, new("retain", StoreArgumentType.Flag, false, "Whether the message is retained on the topic.")],
                PublishAsync),
            new("enqueue", StoreOperationKind.Seed, "Puts a message into a declared queue and saves the bus; an undeclared queue is refused.",
                [QueueName, new("topic", StoreArgumentType.Text, false, "The message's topic; defaults to the queue's name."), Payload],
                EnqueueAsync),
            new("browse_queue", StoreOperationKind.List, "Lists a queue's ready messages in delivery order without consuming any.",
                [QueueName, AfterPosition, Limit("The most messages to return, 1 to 1000 (default 100).")],
                BrowseQueueAsync),
            new("read_retained", StoreOperationKind.Read, "Reads a topic's retained message without dropping it.",
                [Topic("The canonical topic name.")],
                ReadRetainedAsync),
            new("read_log", StoreOperationKind.List, "Reads a topic log's records from an offset without moving any offset.",
                [Topic("The canonical topic name."), new("from_offset", StoreArgumentType.Integer, false, "The offset of the first record; 0 (default) is the oldest the log holds."),
                    Limit("The most records to return, 1 to 1000 (default 100).")],
                ReadLogAsync),
        ];
    }

    private static StoreArgument QueueName { get; } = new("queue_name", StoreArgumentType.Text, true, "The queue's name.");

    private static StoreArgument Payload { get; } = new("payload", StoreArgumentType.Bytes, true, "The payload bytes.");

    private static StoreArgument AfterPosition { get; } = new("after_position", StoreArgumentType.Integer, false, "The position of the last message seen; -1 (default) starts at the first.");

    private static StoreArgument Topic(string description) => new("topic", StoreArgumentType.Text, true, description);

    private static StoreArgument Limit(string description) => new("limit", StoreArgumentType.Integer, false, description);

    private static int AsInt(long? number, int whenAbsent) =>
        (int)Math.Clamp(number ?? whenAbsent, int.MinValue, int.MaxValue);

    private static T Found<T>(ComposedReadResult<T> read) =>
        read.IsFound ? read.Value! : throw new StoreOperationRefusedException(read.Reason!);

    private async Task PublishAsync(StoreArgumentValues arguments, IStoreResultWriter writer, CancellationToken cancellationToken)
    {
        var message = new BusMessage(arguments.Text("topic")!, arguments.Bytes("payload")) { Retain = arguments.Flag("retain") };
        var result = await SeedPublishAsync(message, cancellationToken);
        RefuseUnlessSucceeded(result.Outcome);
        writer.Number("delivered_subscription_count", result.DeliveredSubscriptionCount);
        writer.Number("queued_count", result.QueuedCount);
        writer.Number("full_queue_count", result.FullQueueCount);
        writer.Number("log_offset", result.LogOffset.GetValueOrDefault(-1));
    }

    private async Task EnqueueAsync(StoreArgumentValues arguments, IStoreResultWriter writer, CancellationToken cancellationToken)
    {
        var queueName = arguments.Text("queue_name")!;
        var message = new BusMessage(arguments.Text("topic") ?? queueName, arguments.Bytes("payload"));
        RefuseUnlessSucceeded(await SeedEnqueueAsync(queueName, message, cancellationToken));
        writer.Text("queue_name", queueName);
    }

    private Task BrowseQueueAsync(StoreArgumentValues arguments, IStoreResultWriter writer, CancellationToken cancellationToken)
    {
        var page = Found(BrowseQueue(arguments.Text("queue_name")!, AsInt(arguments.Integer("after_position"), FirstPosition), AsInt(arguments.Integer("limit"), DefaultPageSize)));
        writer.Number("ready_count", page.ReadyCount);
        writer.Number("in_flight_count", page.InFlightCount);
        writer.Flag("has_more", page.HasMore);
        writer.BeginList("messages");
        foreach (var browsed in page.Messages)
        {
            writer.BeginItem();
            writer.Number("position", browsed.Position);
            writer.Text("topic", browsed.Message.Topic);
            writer.Bytes("payload", browsed.Message.Payload);
            writer.EndItem();
        }

        writer.EndList();
        return Task.CompletedTask;
    }

    private Task ReadRetainedAsync(StoreArgumentValues arguments, IStoreResultWriter writer, CancellationToken cancellationToken)
    {
        var message = Found(ReadRetainedMessage(arguments.Text("topic")!));
        writer.Text("topic", message.Topic);
        writer.Bytes("payload", message.Payload);
        writer.Text("content_type", message.ContentType);
        return Task.CompletedTask;
    }

    private Task ReadLogAsync(StoreArgumentValues arguments, IStoreResultWriter writer, CancellationToken cancellationToken)
    {
        var page = Found(ReadLog(arguments.Text("topic")!, arguments.Integer("from_offset") ?? 0, AsInt(arguments.Integer("limit"), DefaultPageSize)));
        writer.Number("next_offset", page.NextOffset);
        writer.Number("high_watermark", page.HighWatermark);
        writer.Flag("has_more", page.HasMore);
        writer.BeginList("records");
        foreach (var record in page.Records)
        {
            writer.BeginItem();
            writer.Number("offset", record.Offset);
            writer.Bytes("payload", record.Message.Payload);
            writer.EndItem();
        }

        writer.EndList();
        return Task.CompletedTask;
    }

    private static void RefuseUnlessSucceeded(MessageBusOutcome outcome)
    {
        if (outcome != MessageBusOutcome.Succeeded)
        {
            throw new StoreOperationRefusedException($"the message bus refused the message: {outcome}");
        }
    }

    private static async Task CopyFolderAsync(
        IStoreFolder folder,
        string folderPath,
        InMemoryContentFileSystem memory,
        string memoryPath,
        Dictionary<string, byte[]> read,
        CancellationToken cancellationToken)
    {
        foreach (var name in await ListFolderAsync(folder, folderPath, cancellationToken))
        {
            var relative = folderPath.Length == 0 ? name : $"{folderPath}/{name}";
            var memoryEntryPath = Path.Join(memoryPath, name);
            if (await ReadFileAsync(folder, relative, cancellationToken) is { } bytes)
            {
                read[relative] = bytes;
                await WriteMemoryFileAsync(memory, memoryEntryPath, bytes, cancellationToken);
            }
            else
            {
                await CopyFolderAsync(folder, relative, memory, memoryEntryPath, read, cancellationToken);
            }
        }
    }

    private static async Task CopyOlderRetainedFileAsync(
        IStoreFolder stateRoot, InMemoryContentFileSystem memory, string virtualSurlPath, CancellationToken cancellationToken)
    {
        if (await ReadFileAsync(stateRoot, OlderRetainedPath, cancellationToken) is { } bytes)
        {
            await WriteMemoryFileAsync(memory, Path.Join(virtualSurlPath, "mqtt", "retained-messages"), bytes, cancellationToken);
        }
    }

    private static async Task WriteChangesBackAsync(
        IStoreFolder folder,
        InMemoryContentFileSystem memory,
        string memoryPath,
        string folderPath,
        Dictionary<string, byte[]> read,
        CancellationToken cancellationToken)
    {
        foreach (var name in memory.EnumerateDirectoryEntryNames(memoryPath).Order(StringComparer.Ordinal))
        {
            var memoryEntryPath = Path.Join(memoryPath, name);
            var relative = folderPath.Length == 0 ? name : $"{folderPath}/{name}";
            if (memory.GetEntryKind(memoryEntryPath) == ContentEntryKind.Directory)
            {
                await WriteChangesBackAsync(folder, memory, memoryEntryPath, relative, read, cancellationToken);
                continue;
            }

            byte[] bytes;
            await using (var stream = memory.OpenFileForAsyncRead(memoryEntryPath))
            {
                bytes = await ReadAllAsync(stream, cancellationToken);
            }

            // A file the load did not read is compared with nothing; the load writes no empty file.
            if (!bytes.AsSpan().SequenceEqual(read.GetValueOrDefault(relative)))
            {
                await WriteBackAsync(folder, relative, bytes, cancellationToken);
            }
        }
    }

    // As the load from disk does, a failed write ends nothing: the bus keeps the change and its next save writes it.
    private static async Task WriteBackAsync(IStoreFolder folder, string path, byte[] bytes, CancellationToken cancellationToken)
    {
        try
        {
            await folder.WriteReplacingAsync(path, bytes, cancellationToken);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            // Nothing to do: see above.
        }
    }

    private static async Task<IReadOnlyList<string>> ListFolderAsync(IStoreFolder folder, string path, CancellationToken cancellationToken)
    {
        try
        {
            return await folder.ListAsync(path, cancellationToken);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            throw new StoreLoadException(PathIn(folder, path), exception.Message);
        }
    }

    private static async Task<byte[]?> ReadFileAsync(IStoreFolder folder, string path, CancellationToken cancellationToken)
    {
        try
        {
            return await ReadOpenedFileAsync(folder, path, cancellationToken);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            throw new StoreLoadException(PathIn(folder, path), exception.Message);
        }
    }

    private static async Task<byte[]?> ReadOpenedFileAsync(IStoreFolder folder, string path, CancellationToken cancellationToken)
    {
        await using var stream = await folder.OpenReadAsync(path, cancellationToken);
        return stream is null ? null : await ReadAllAsync(stream, cancellationToken);
    }

    private static async Task<byte[]> ReadAllAsync(Stream stream, CancellationToken cancellationToken)
    {
        var bytes = new MemoryStream();
        await stream.CopyToAsync(bytes, cancellationToken);
        return bytes.ToArray();
    }

    private static async Task WriteMemoryFileAsync(
        InMemoryContentFileSystem memory, string path, byte[] bytes, CancellationToken cancellationToken)
    {
        memory.CreateDirectory(Path.GetDirectoryName(path)!);
        await using var stream = memory.CreateFileForAsyncWrite(path);
        await stream.WriteAsync(bytes, cancellationToken);
    }

    private static string PathIn(IStoreFolder folder, string path) =>
        path.Length == 0 ? folder.Description : Path.Join(folder.Description, path);

    // A path under the in-memory copy is named as the same path under the real .surl folder.
    private static string RealPathOf(string path, string virtualSurlPath, IStoreFolder stateRoot) =>
        stateRoot.Description + path[virtualSurlPath.Length..];

    // Never cancelled: a message the bus took is written though its seeder gave up.
    private async Task SaveBusAsync()
    {
        var saved = await bus.SaveChangesAsync(CancellationToken.None);
        if (saved.FailureMessage is { } failure)
        {
            throw new IOException(failure);
        }
    }
}
