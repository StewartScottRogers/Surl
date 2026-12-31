using System.Globalization;
using Surl.Content;
using Surl.Protocol.Abstractions;

namespace Surl.Composition.Stores;

/// <summary>
/// The content store, with its object metadata index, as an <see cref="ISurlStore"/> (ADR-0200, decisions 2 and 5):
/// its reset, snapshot and restore, and its seed, read and list operations described as data under the names
/// <c>put_file</c>, <c>read_file</c>, <c>list_folder</c>, <c>delete_file</c>, <c>set_read_only</c> and
/// <c>create_folder</c>. <c>ComposedStores</c>' typed content members forward here, so the typed call and the
/// generic call give one answer. It is the worked example a new file-like store copies. Every operation writes an
/// <c>outcome</c> member first, in snake_case (<c>written</c>, <c>done</c>, <c>not_found</c>, <c>too_large</c>,
/// <c>refused</c> and so on), so a refusal the typed member returns as a value is a value here too; a path a request
/// may not name is a <see cref="StoreOperationRefusedException"/>. The deletion and read-only operations are
/// <see cref="StoreOperationKind.Seed"/> operations because they change the store; they publish what their typed
/// members publish.
/// </summary>
/// <param name="content">The content store.</param>
/// <param name="metadataIndex">The content store's object metadata index, reset, snapshotted and restored with it.</param>
public sealed class ContentStoreRegistration(ContentStore content, ObjectMetadataIndex metadataIndex) : ISurlStore
{
    private const string RequestPathArgument = "request_path";

    /// <inheritdoc />
    public StoreName Name => StoreName.Content;

    /// <inheritdoc />
    public IReadOnlyList<StoreName> Dependencies => BuiltInStoreOrder.Before(Name);

    /// <inheritdoc />
    public IReadOnlyList<StoreName> LoadsAfter { get; } = [StoreName.Directory];

    /// <inheritdoc />
    public IReadOnlyList<StoreAgreement> Agreements => [];

    /// <inheritdoc />
    public string? FolderName => null;

    /// <inheritdoc />
    public IReadOnlyList<StoreOperation> Operations { get; } = DescribeOperations(content);

    /// <inheritdoc />
    public Task ResetAsync(CancellationToken cancellationToken) => content.ResetAsync(metadataIndex, cancellationToken);

    /// <inheritdoc />
    public async Task<StoreSnapshot> TakeSnapshotAsync(long remainingBytes, CancellationToken cancellationToken)
    {
        var snapshot = await content.TakeSnapshotAsync(metadataIndex, cancellationToken);
        return new(snapshot.ByteCount, restoreCancellation => content.RestoreAsync(snapshot, restoreCancellation));
    }

    /// <inheritdoc />
    public Task LoadAsync(StoreLoadContext context, CancellationToken cancellationToken) => Task.CompletedTask;

    /// <summary>
    /// Writes the content store's owner and link records files again when their last rewrite failed
    /// (<see cref="ContentStore.SaveUnsavedOwners"/>, <see cref="ContentStore.SaveUnsavedLinks"/>); every other change
    /// was written as it was made.
    /// </summary>
    /// <param name="folder">Not used: the content store knows where its file is.</param>
    /// <param name="cancellationToken">Not used.</param>
    /// <returns>A completed task.</returns>
    /// <exception cref="IOException">The owner or link records still cannot be written.</exception>
    public Task SaveAsync(IStoreFolder folder, CancellationToken cancellationToken)
    {
        try
        {
            content.SaveUnsavedOwners();
        }
        finally
        {
            content.SaveUnsavedLinks();
        }

        return Task.CompletedTask;
    }

    /// <summary>
    /// With a data directory, loads <paramref name="content"/>'s owners and groups from
    /// <c>&lt;data directory&gt;/.surl/owners</c> and keeps them there from then on
    /// (<see cref="ContentStore.LoadAndPersistOwnersAsync"/>, ADR-0241 decision 2); without one does nothing.
    /// </summary>
    /// <param name="content">The content store.</param>
    /// <param name="dataDirectory">The <c>--directory</c> path, or <see langword="null"/> when there is none.</param>
    /// <param name="cancellationToken">Cancels the read.</param>
    /// <returns><see langword="null"/>, or the message after the <c>surl: </c> prefix when the file cannot be loaded.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="content"/> is <see langword="null"/>.</exception>
    public static async Task<string?> LoadOwnersAsync(ContentStore content, string? dataDirectory, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(content);
        if (dataDirectory is null)
        {
            return null;
        }

        try
        {
            await content.LoadAndPersistOwnersAsync(cancellationToken);
            return null;
        }
        catch (OwnerRecordsLoadException failure)
        {
            return $"(37) Could not read {failure.FilePath}: {failure.Message}";
        }
    }

    /// <summary>
    /// With a data directory, loads <paramref name="content"/>'s peer links from
    /// <c>&lt;data directory&gt;/.surl/links</c> and keeps them there from then on
    /// (<see cref="ContentStore.LoadAndPersistLinksAsync"/>, ADR-0242 decision 9); without one does nothing.
    /// </summary>
    /// <param name="content">The content store.</param>
    /// <param name="dataDirectory">The <c>--directory</c> path, or <see langword="null"/> when there is none.</param>
    /// <param name="cancellationToken">Cancels the read.</param>
    /// <returns><see langword="null"/>, or the message after the <c>surl: </c> prefix when the file cannot be loaded.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="content"/> is <see langword="null"/>.</exception>
    public static async Task<string?> LoadLinksAsync(ContentStore content, string? dataDirectory, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(content);
        if (dataDirectory is null)
        {
            return null;
        }

        try
        {
            await content.LoadAndPersistLinksAsync(cancellationToken);
            return null;
        }
        catch (LinkRecordsLoadException failure)
        {
            return $"(37) Could not read {failure.FilePath}: {failure.Message}";
        }
    }

    /// <summary>
    /// Builds the object metadata index the content store holds from the <c>index</c> file its
    /// <see cref="StoreLoadContext.Folder"/> holds (<c>&lt;data directory&gt;/.surl/objects</c>, ADR-0200 decision 2):
    /// the entries the start loads. A folder that is not
    /// durable gives an empty index held in memory only, and nothing is read from it.
    /// </summary>
    /// <param name="context">The folders to read from.</param>
    /// <param name="fileSystem">The file system the content store serves, which the index stamps entries against.</param>
    /// <param name="servedRoot">The full path of the directory being served.</param>
    /// <param name="events">Where the index publishes each stored metadata; nowhere when <see langword="null"/>.</param>
    /// <param name="cancellationToken">Cancels the read.</param>
    /// <returns>The index.</returns>
    /// <exception cref="StoreLoadException">The file cannot be read or is not an object metadata index.</exception>
    public static async Task<ObjectMetadataIndex> LoadAsync(
        StoreLoadContext context,
        IContentFileSystem fileSystem,
        string servedRoot,
        ISurlEventPublisher? events,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(context);
        var index = new ObjectMetadataIndex(fileSystem, servedRoot, persists: context.Folder.IsDurable, events: events);
        if (!context.Folder.IsDurable)
        {
            return index;
        }

        try
        {
            await using var source = await context.Folder.OpenReadAsync(ObjectMetadataIndex.IndexFileName, cancellationToken);
            await index.LoadFromAsync(source, cancellationToken);
        }
        catch (Exception failure) when (failure is ObjectMetadataIndexLoadException or IOException or UnauthorizedAccessException)
        {
            throw new StoreLoadException(Path.Join(context.Folder.Description, ObjectMetadataIndex.IndexFileName), failure.Message);
        }

        return index;
    }

    /// <summary>Writes a file as <c>ComposedStores.SeedFileAsync</c> does.</summary>
    /// <param name="requestPath">Where the file goes, as a request path.</param>
    /// <param name="contents">The file's bytes, read to its end.</param>
    /// <param name="cancellationToken">Cancels the write.</param>
    /// <returns>Whether the file was written, not permitted, or too large.</returns>
    public Task<ContentUploadResult> SeedFileAsync(string requestPath, Stream contents, CancellationToken cancellationToken) =>
        content.SeedFileAsync(requestPath, contents, cancellationToken);

    /// <summary>The content store this store resets and snapshots.</summary>
    public ContentStore Content => content;

    /// <summary>The object metadata index reset, snapshotted and restored with the content store.</summary>
    public ObjectMetadataIndex MetadataIndex => metadataIndex;

    /// <summary>Reads one file as <c>ComposedStores.ReadFileAsync</c> does.</summary>
    /// <param name="requestPath">The file's path, as a request path.</param>
    /// <param name="cancellationToken">Cancels the read.</param>
    /// <returns>The file, or why it is not returned.</returns>
    public Task<ComposedReadResult<ComposedFileContents>> ReadFileAsync(string requestPath, CancellationToken cancellationToken) =>
        ReadFileAsync(content, requestPath, cancellationToken);

    /// <summary>Lists a folder as <c>ComposedStores.ListFolder</c> does.</summary>
    /// <param name="requestPath">The folder's path, as a request path.</param>
    /// <param name="afterName">The last name of the previous page, or <see langword="null"/>.</param>
    /// <param name="limit">The most entries to return.</param>
    /// <param name="cancellationToken">Cancels the listing.</param>
    /// <returns>The page, or why it is not returned.</returns>
    public ComposedReadResult<ComposedFolderPage> ListFolder(string requestPath, string? afterName, int limit, CancellationToken cancellationToken) =>
        ListFolder(content, requestPath, afterName, limit, cancellationToken);

    /// <summary>Deletes a file as <c>ComposedStores.DeleteFileAsync</c> does.</summary>
    /// <param name="requestPath">The file's path, as a request path.</param>
    /// <returns>What happened.</returns>
    public Task<ContentChangeResult> DeleteFileAsync(string requestPath) =>
        Task.FromResult(content.DeleteFileForTheTest(requestPath));

    /// <summary>Marks a file read-only or writable as <c>ComposedStores.SetFileReadOnlyAsync</c> does.</summary>
    /// <param name="requestPath">The file's path, as a request path.</param>
    /// <param name="isReadOnly">Whether the file becomes read-only.</param>
    /// <returns>What happened.</returns>
    public Task<ContentChangeResult> SetFileReadOnlyAsync(string requestPath, bool isReadOnly) =>
        Task.FromResult(content.SetFileReadOnlyForTheTest(requestPath, isReadOnly));

    /// <summary>Sets an entry's owner and group as <c>ComposedStores.SetFileOwnerAsync</c> does.</summary>
    /// <param name="requestPath">The entry's path, as a request path.</param>
    /// <param name="ownerId">The owner's ID.</param>
    /// <param name="groupId">The group's ID.</param>
    /// <returns>What happened.</returns>
    public Task<ContentChangeResult> SetFileOwnerAsync(string requestPath, uint ownerId, uint groupId) =>
        Task.FromResult(content.SetOwnerForTheTest(requestPath, ownerId, groupId));

    /// <summary>Makes a peer link as <c>ComposedStores.CreateFileLinkAsync</c> does.</summary>
    /// <param name="requestPath">Where the link goes, as a request path.</param>
    /// <param name="target">The target.</param>
    /// <returns>What became of it.</returns>
    public Task<ContentLinkResult> CreateFileLinkAsync(string requestPath, string target) =>
        Task.FromResult(content.CreateLinkForTheTest(requestPath, target));

    /// <summary>Reads a peer link's target as <c>ComposedStores.ReadFileLink</c> does.</summary>
    /// <param name="requestPath">The link's path, as a request path.</param>
    /// <returns>The target, or why it is not returned.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="requestPath"/> is <see langword="null"/>.</exception>
    public ComposedReadResult<string> ReadFileLink(string requestPath)
    {
        ArgumentNullException.ThrowIfNull(requestPath);
        var mapping = content.MapRequestPathForTheTest(requestPath);
        if (!mapping.IsMapped)
        {
            return ComposedReadResult<string>.Failed(ComposedReadOutcome.Refused, $"The path is not one a request may name ({mapping.Refusal}).");
        }

        return content.ReadPeerLinkTarget(mapping) is { } target
            ? ComposedReadResult<string>.Of(target)
            : ComposedReadResult<string>.Failed(ComposedReadOutcome.NotFound, $"no link at {requestPath}");
    }
    /// <summary>Creates a folder as <c>ComposedStores.SeedFolder</c> does.</summary>
    /// <param name="requestPath">The folder's path, as a request path.</param>
    /// <returns>What happened.</returns>
    public ContentChangeResult SeedFolder(string requestPath) => content.SeedFolder(requestPath);

    /// <summary>Reads one file as <c>ComposedStores.ReadFileAsync</c> does.</summary>
    /// <param name="content">The content store.</param>
    /// <param name="requestPath">The file's path, as a request path.</param>
    /// <param name="cancellationToken">Cancels the read.</param>
    /// <returns>The file, or why it is not returned.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="requestPath"/> is <see langword="null"/>.</exception>
    public static async Task<ComposedReadResult<ComposedFileContents>> ReadFileAsync(ContentStore content, string requestPath, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(requestPath);
        var mapping = content.MapRequestPathForTheTest(requestPath);
        if (!mapping.IsMapped)
        {
            return ComposedReadResult<ComposedFileContents>.Failed(ComposedReadOutcome.Refused, $"The path is not one a request may name ({mapping.Refusal}).");
        }

        var status = content.GetFileStatus(mapping);
        if (status is null)
        {
            return ComposedReadResult<ComposedFileContents>.Failed(ComposedReadOutcome.NotFound, $"No file at {requestPath}.");
        }

        if (status.Length > StoreReadLimit.MaxReadBytes)
        {
            return ComposedReadResult<ComposedFileContents>.Failed(ComposedReadOutcome.TooLarge, $"The file is {status.Length} bytes; a read returns at most {StoreReadLimit.MaxReadBytes}.");
        }

        using var buffer = new MemoryStream();
        _ = await content.CopyFileBytesAsync(mapping, ContentByteRange.WholeFile(status.Length), buffer, cancellationToken);
        return ComposedReadResult<ComposedFileContents>.Of(new(buffer.ToArray(), status.Length, status.LastModifiedUtc, ContentMediaTypes.Of(requestPath)));
    }

    /// <summary>Lists a folder as <c>ComposedStores.ListFolder</c> does.</summary>
    /// <param name="content">The content store.</param>
    /// <param name="requestPath">The folder's path, as a request path.</param>
    /// <param name="afterName">The last name seen, or <see langword="null"/> to start at the first.</param>
    /// <param name="limit">The most children to return, 1 to 1000.</param>
    /// <param name="cancellationToken">Cancels the listing.</param>
    /// <returns>The page, or why it is not returned.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="requestPath"/> is <see langword="null"/>.</exception>
    public static ComposedReadResult<ComposedFolderPage> ListFolder(ContentStore content, string requestPath, string? afterName, int limit, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(requestPath);
        if (limit is < 1 or > 1000)
        {
            return ComposedReadResult<ComposedFolderPage>.Failed(ComposedReadOutcome.Refused, "The limit must be 1 to 1000.");
        }

        var mapping = content.MapRequestPathForTheTest(requestPath);
        if (!mapping.IsMapped)
        {
            return ComposedReadResult<ComposedFolderPage>.Failed(ComposedReadOutcome.Refused, $"The path is not one a request may name ({mapping.Refusal}).");
        }

        var listing = content.ListDirectoryWhateverTheListingSwitchSays(mapping, cancellationToken);
        if (!listing.IsListed)
        {
            return ComposedReadResult<ComposedFolderPage>.Failed(ComposedReadOutcome.NotFound, $"No folder at {requestPath}.");
        }

        var after = listing.Entries
            .Where(entry => afterName is null || string.CompareOrdinal(entry.Name, afterName) > 0)
            .OrderBy(entry => entry.Name, StringComparer.Ordinal)
            .ToList();
        var page = after.Take(limit)
            .Select(entry => new ComposedFolderEntry(entry.Name, entry.Kind == ContentEntryKind.Directory, entry.Length) { IsReadOnly = entry.IsReadOnly, OwnerId = entry.OwnerId, GroupId = entry.GroupId })
            .ToList();
        return ComposedReadResult<ComposedFolderPage>.Of(new(page, after.Count > limit));
    }

    private static List<StoreOperation> DescribeOperations(ContentStore content) =>
    [
        new(
            "put_file",
            StoreOperationKind.Seed,
            "Writes a file into the content store, never consulting the fault plan.",
            [PathArgument("Where the file goes, as a request path."), new("contents", StoreArgumentType.Bytes, true, "The file's bytes.")],
            async (arguments, writer, cancellationToken) =>
            {
                using var source = new MemoryStream(arguments.Bytes("contents").ToArray());
                writer.Text("outcome", SnakeCase(await content.SeedFileAsync(NamableRequestPath(content, arguments), source, cancellationToken)));
            })
        {
            CheckArguments = arguments => NamableRequestPath(content, arguments),
        },
        new(
            "read_file",
            StoreOperationKind.Read,
            "Reads one file's exact bytes with its size, modification time and content type.",
            [PathArgument("The file's path, as a request path.")],
            async (arguments, writer, cancellationToken) =>
                WriteFile(writer, await ReadFileAsync(content, arguments.Text(RequestPathArgument)!, cancellationToken))),
        new(
            "list_folder",
            StoreOperationKind.List,
            "Lists a folder's children in ordinal order of name, whatever the listing switch says.",
            [
                PathArgument("The folder's path, as a request path; / for the root."),
                new("after_name", StoreArgumentType.Text, false, "The last name seen; leave out to start at the first."),
                new("limit", StoreArgumentType.Integer, true, "The most children to return, 1 to 1000."),
            ],
            (arguments, writer, cancellationToken) =>
            {
                var limit = (int)Math.Clamp(arguments.Integer("limit")!.Value, int.MinValue, int.MaxValue);
                WriteFolder(writer, ListFolder(content, arguments.Text(RequestPathArgument)!, arguments.Text("after_name"), limit, cancellationToken));
                return Task.CompletedTask;
            }),
        new(
            "delete_file",
            StoreOperationKind.Seed,
            "Deletes a file, never consulting the fault plan; publishes Deleted.",
            [PathArgument("The file's path, as a request path.")],
            (arguments, writer, _) => ChangeCompleted(writer, () => content.DeleteFileForTheTest(NamableRequestPath(content, arguments))))
        {
            CheckArguments = arguments => NamableRequestPath(content, arguments),
        },
        new(
            "set_read_only",
            StoreOperationKind.Seed,
            "Marks a stored file read-only, or writable again.",
            [PathArgument("The file's path, as a request path."), new("is_read_only", StoreArgumentType.Flag, true, "True to mark the file read-only, false to make it writable.")],
            (arguments, writer, _) => ChangeCompleted(writer, () => content.SetFileReadOnlyForTheTest(NamableRequestPath(content, arguments), arguments.Flag("is_read_only"))))
        {
            CheckArguments = arguments => NamableRequestPath(content, arguments),
        },
        new(
            "create_folder",
            StoreOperationKind.Seed,
            "Creates a folder, never consulting the fault plan.",
            [PathArgument("Where the folder goes, as a request path.")],
            (arguments, writer, _) => ChangeCompleted(writer, () => content.SeedFolder(NamableRequestPath(content, arguments))))
        {
            CheckArguments = arguments => NamableRequestPath(content, arguments),
        },
    ];

    private static StoreArgument PathArgument(string description) => new(RequestPathArgument, StoreArgumentType.Text, true, description);

    private static Task ChangeCompleted(IStoreResultWriter writer, Func<ContentChangeResult> change)
    {
        writer.Text("outcome", SnakeCase(change()));
        return Task.CompletedTask;
    }

    // The request path as given when the store will map it; else the refusal every content operation answers
    // for a path a request may not name, so no operation lets the store's ArgumentException reach a host.
    private static string NamableRequestPath(ContentStore content, StoreArgumentValues arguments)
    {
        var requestPath = arguments.Text(RequestPathArgument)!;
        var mapping = content.MapRequestPathForTheTest(requestPath);
        return mapping.IsMapped
            ? requestPath
            : throw new StoreOperationRefusedException($"The path is not one a request may name ({mapping.Refusal}).");
    }

    private static void WriteFile(IStoreResultWriter writer, ComposedReadResult<ComposedFileContents> read)
    {
        WriteOutcome(writer, read);
        if (read.Value is { } file)
        {
            writer.Bytes("contents", file.Bytes);
            writer.Number("byte_count", file.ByteCount);
            writer.Text("modified_at", file.ModifiedAt.ToString("O", CultureInfo.InvariantCulture));
            writer.Text("content_type", file.ContentType);
        }
    }

    private static void WriteFolder(IStoreResultWriter writer, ComposedReadResult<ComposedFolderPage> read)
    {
        WriteOutcome(writer, read);
        if (read.Value is not { } page)
        {
            return;
        }

        writer.BeginList("entries");
        foreach (var entry in page.Entries)
        {
            writer.BeginItem();
            writer.Text("name", entry.Name);
            writer.Flag("is_folder", entry.IsFolder);
            writer.Flag("is_read_only", entry.IsReadOnly);
            if (entry.ByteCount is { } byteCount)
            {
                writer.Number("byte_count", byteCount);
            }

            writer.EndItem();
        }

        writer.EndList();
        writer.Flag("has_more", page.HasMore);
    }

    private static void WriteOutcome<T>(IStoreResultWriter writer, ComposedReadResult<T> read)
    {
        writer.Text("outcome", SnakeCase(read.Outcome));
        if (read.Reason is not null)
        {
            writer.Text("reason", read.Reason);
        }
    }

    private static string SnakeCase<TEnum>(TEnum value)
        where TEnum : struct, Enum
    {
        var name = value.ToString();
        var snake = new System.Text.StringBuilder(name.Length + 2);
        for (var index = 0; index < name.Length; index++)
        {
            if (index > 0 && char.IsUpper(name[index]))
            {
                snake.Append('_');
            }

            snake.Append(char.ToLowerInvariant(name[index]));
        }

        return snake.ToString();
    }
}
