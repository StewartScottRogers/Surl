using Surl.Protocol.Abstractions;

namespace Surl.Content;

/// <content>
/// Store control for a test that uses Surl as a stand-in (ADR-0124 decision 3): seed files and
/// folders before a client connects, reset to the configured state between tests, and take and
/// restore an in-memory snapshot.
/// </content>
public sealed partial class ContentStore
{
    private const string OnDiskMessage =
        "The content store is on disk (--directory): reset, snapshot and restore are refused so a test never empties a real directory.";

    // Who seeds: the test itself, not a peer, so it reaches every share and is not held to
    // --allow-uploads, readonly or share access (ADR-0124 decision 3).
    private static readonly ContentCaller TheTest = ContentCaller.AnonymousOn(null);

    // What the in-memory file systems held when the store was made - the files a host supplied
    // at start - or null when any file system is not in memory, and so the store is on disk.
    private readonly IReadOnlyList<(InMemoryContentFileSystem FileSystem, InMemoryContentFileSystemContents Contents)>? configuredContents;

    /// <summary>
    /// Whether <see cref="ResetAsync(ObjectMetadataIndex?, CancellationToken)"/>,
    /// <see cref="TakeSnapshotAsync(ObjectMetadataIndex?, CancellationToken)"/> and
    /// <see cref="RestoreAsync(ContentStoreSnapshot, CancellationToken)"/> are allowed: only when
    /// the root and every share are held in an <see cref="InMemoryContentFileSystem"/>. A store on
    /// disk (<c>--directory</c>) refuses them, so a test fixture can never empty a real directory
    /// (ADR-0124 decision 3).
    /// </summary>
    public bool IsControllable => configuredContents is not null;

    /// <summary>
    /// Seeds a file for a test before its client connects: writes <paramref name="contents"/> at
    /// <paramref name="requestPath"/>, creating each missing folder above it, through the same
    /// write an upload takes (ADR-0124 decision 3).
    /// </summary>
    /// <remarks>
    /// <para>
    /// A seed is the test's own write, not a peer's: it needs neither
    /// <see cref="ContentExposureOptions.AllowUploads"/> nor write access to a share, reaches a
    /// <c>readonly</c> share and a share whatever its schemes, and never asks the fault plan, so an
    /// out-of-space rule cannot trip it. Every other rule of an upload holds: a path under
    /// <c>/.surl</c> or hidden by the exposure options, a trailing <c>/</c>, a directory at the
    /// path, or a file where a folder above it must be is
    /// <see cref="ContentUploadResult.NotPermitted"/>, and more than
    /// <see cref="ContentExposureOptions.MaxUploadBytes"/> is
    /// <see cref="ContentUploadResult.TooLarge"/>. Seeding a store on disk is ordinary writing and
    /// is allowed.
    /// </para>
    /// <para>
    /// The test is not held to a read-only mark (ADR-0198 decision 6): a seed over a read-only
    /// file replaces it with a writable one, clearing the mark just before the rename, so a seed
    /// that is refused leaves the file as it was.
    /// </para>
    /// <para>
    /// Each folder created publishes a <see cref="StoreChange.Seeded"/> change with no byte count,
    /// then the file publishes one with its length.
    /// </para>
    /// </remarks>
    /// <param name="requestPath">Where the file goes, as a request path: <c>/</c>-separated,
    /// percent-encoded, a share's name first to reach a share.</param>
    /// <param name="contents">The file's bytes, read to its end.</param>
    /// <param name="cancellationToken">Cancels the write; throws
    /// <see cref="OperationCanceledException"/>.</param>
    /// <returns>Whether the file was written, not permitted, or too large.</returns>
    /// <exception cref="ArgumentException"><paramref name="requestPath"/> is a path a request may not
    /// name, such as one with a <c>..</c> segment.</exception>
    /// <exception cref="ArgumentNullException"><paramref name="contents"/> is null.</exception>
    public async Task<ContentUploadResult> SeedFileAsync(string requestPath, Stream contents, CancellationToken cancellationToken)
    {
        ContentPathMapping mapping = MapForTheTest(requestPath);
        ArgumentNullException.ThrowIfNull(contents);
        cancellationToken.ThrowIfCancellationRequested();
        string location = mapping.Location!;
        IContentFileSystem fileSystem = FileSystemOf(mapping);
        if (mapping.IsAnsweredAsAbsent
            || mapping.NamesADirectory
            || fileSystem.GetEntryKind(location) == ContentEntryKind.Directory
            || !SeedFoldersDownTo(mapping, ParentDirectoryOf(location)))
        {
            return ContentUploadResult.NotPermitted;
        }

        (ContentUploadResult result, long writtenLength) = await WriteThroughTemporaryFileAsync(fileSystem, location, contents, appending: false, RenameOverTargetOfTheTest, cancellationToken);
        if (result != ContentUploadResult.Written)
        {
            return result;
        }

        eventsAndFaults.PublishChange(StoreChange.Seeded, PublishedNameOf(mapping, location), writtenLength);
        return ContentUploadResult.Written;
    }

    /// <summary>
    /// Seeds a folder for a test: creates the folder at <paramref name="requestPath"/> and each
    /// missing folder above it, publishing a <see cref="StoreChange.Seeded"/> change for each one
    /// created (ADR-0124 decision 3).
    /// </summary>
    /// <remarks>
    /// The test's own write, as <see cref="SeedFileAsync(string, Stream, CancellationToken)"/> is.
    /// </remarks>
    /// <param name="requestPath">Where the folder goes, as a request path.</param>
    /// <returns><see cref="ContentChangeResult.Done"/>; <see cref="ContentChangeResult.Exists"/>
    /// when a folder is already there, publishing nothing; or
    /// <see cref="ContentChangeResult.NotPermitted"/> for a path under <c>/.surl</c> or hidden by
    /// the exposure options, or a file at the path or where a folder above it must be.</returns>
    /// <exception cref="ArgumentException"><paramref name="requestPath"/> is a path a request may not
    /// name.</exception>
    public ContentChangeResult SeedFolder(string requestPath)
    {
        ContentPathMapping mapping = MapForTheTest(requestPath);
        if (mapping.IsAnsweredAsAbsent)
        {
            return ContentChangeResult.NotPermitted;
        }

        string location = mapping.Location!;
        return FileSystemOf(mapping).GetEntryKind(location) switch
        {
            ContentEntryKind.Directory => ContentChangeResult.Exists,
            ContentEntryKind.File => ContentChangeResult.NotPermitted,
            _ => SeedFoldersDownTo(mapping, location) ? ContentChangeResult.Done : ContentChangeResult.NotPermitted,
        };
    }

    /// <summary>
    /// Deletes a file for a test (ADR-0124 decision 7's <c>DELETE /v1/files/{path}</c>): the test's own
    /// delete, not a peer's, so it needs neither <see cref="ContentExposureOptions.AllowUploads"/> nor
    /// write access to a share, and never asks the fault plan. A read-only file is deleted too, its
    /// mark cleared first. Publishes one <see cref="StoreChange.Deleted"/> change.
    /// </summary>
    /// <param name="requestPath">The file's path, as a request path.</param>
    /// <returns><see cref="ContentChangeResult.Done"/>; or <see cref="ContentChangeResult.Absent"/>,
    /// publishing nothing, when no file is there - nothing, a folder, a path asked for with a trailing
    /// <c>/</c>, or one under <c>/.surl</c> or hidden by the exposure options.</returns>
    /// <exception cref="ArgumentException"><paramref name="requestPath"/> is a path a request may not
    /// name.</exception>
    public ContentChangeResult DeleteFileForTheTest(string requestPath)
    {
        ContentPathMapping mapping = MapForTheTest(requestPath);
        string location = mapping.Location!;
        if (mapping.PeerLink is { NamesADirectory: false } link)
        {
            return ForgetAndPublishLink(link, exchangeId: null);
        }

        if (CurrentEntryKind(mapping, location) != ContentEntryKind.File)
        {
            return ContentChangeResult.Absent;
        }

        IContentFileSystem fileSystem = FileSystemOf(mapping);
        if (fileSystem.IsReadOnlyFile(location))
        {
            // Windows refuses to delete a file with the read-only attribute.
            fileSystem.SetFileReadOnly(location, false);
        }

        fileSystem.DeleteFile(location);
        ForgetOwners(OwnerKeyAt(mapping, location));
        eventsAndFaults.PublishChange(StoreChange.Deleted, PublishedNameOf(mapping, location), null);
        return ContentChangeResult.Done;
    }

    /// <summary>
    /// Makes a stored file read-only, or writable again, for a test (ADR-0198 decision 6), so it
    /// can prove its client handles a refused upload. The test's own change: it needs neither
    /// <see cref="ContentExposureOptions.AllowUploads"/> nor write access to a share, never asks
    /// the fault plan, and works on a store on disk.
    /// </summary>
    /// <remarks>
    /// Each call that answers <see cref="ContentChangeResult.Done"/>, whether or not the file
    /// already was as asked, publishes one <see cref="StoreChange.MadeReadOnly"/> or
    /// <see cref="StoreChange.MadeWritable"/> change with no byte count and no exchange. A snapshot
    /// carries the mark, a restore puts it back, and a reset returns each file to the mark it had
    /// in the configured state.
    /// </remarks>
    /// <param name="requestPath">The file's path, as a request path.</param>
    /// <param name="isReadOnly"><see langword="true"/> to mark the file read-only,
    /// <see langword="false"/> to make it writable.</param>
    /// <returns><see cref="ContentChangeResult.Done"/>; or <see cref="ContentChangeResult.Absent"/>,
    /// changing and publishing nothing, when no file is there - nothing, a folder, a path asked for
    /// with a trailing <c>/</c>, or one under <c>/.surl</c> or hidden by the exposure options.</returns>
    /// <exception cref="ArgumentException"><paramref name="requestPath"/> is a path a request may not
    /// name.</exception>
    /// <exception cref="NotSupportedException">The file system marks no file.</exception>
    public ContentChangeResult SetFileReadOnlyForTheTest(string requestPath, bool isReadOnly)
    {
        ContentPathMapping mapping = MapForTheTest(requestPath);
        string location = mapping.Location!;
        if (CurrentEntryKind(mapping, location) != ContentEntryKind.File)
        {
            return ContentChangeResult.Absent;
        }

        FileSystemOf(mapping).SetFileReadOnly(location, isReadOnly);
        StoreChange change = isReadOnly ? StoreChange.MadeReadOnly : StoreChange.MadeWritable;
        eventsAndFaults.PublishChange(change, PublishedNameOf(mapping, location), null);
        return ContentChangeResult.Done;
    }

    /// <summary>
    /// Returns the store to its configured state (ADR-0124 decision 3): what the in-memory file
    /// systems held when the store was made - the files a host supplied at start - with every
    /// share's folder and every bucket's content path there as a folder, no object metadata, no link
    /// (ADR-0242 decision 9) and no
    /// owner or group (ADR-0241 decision 2). Each file is read-only or writable as it was in that state.
    /// </summary>
    /// <remarks>
    /// Waits for no one: open sessions keep their connections and see the configured state on
    /// their next command, and an upload in progress fails at its commit with the store's
    /// ordinary write failure. Publishes one <see cref="StoreChange.Reset"/> change named
    /// <c>/</c>.
    /// </remarks>
    /// <param name="metadataIndex">The store's object metadata index, emptied with it; null when
    /// the store has none.</param>
    /// <param name="cancellationToken">Cancels the wait for the index's lock, before anything
    /// changes.</param>
    /// <returns>A task that completes once the store is reset.</returns>
    /// <exception cref="InvalidOperationException">The store, or the index, is on disk
    /// (<see cref="IsControllable"/> is false).</exception>
    public async Task ResetAsync(ObjectMetadataIndex? metadataIndex, CancellationToken cancellationToken)
    {
        var configured = RequireInMemory(metadataIndex);
        if (metadataIndex is not null)
        {
            await metadataIndex.ReplaceEntriesAsync(new ObjectMetadataIndexContents(new Dictionary<string, ObjectMetadataEntry>()), cancellationToken);
        }

        foreach (var (fileSystem, contents) in configured)
        {
            fileSystem.ReplaceContents(contents);
        }

        ReplaceOwners(new Dictionary<string, Ownership>());
        ReplaceLinks(new Dictionary<string, PeerLink>());
        CreateConfiguredFolders();
        eventsAndFaults.PublishChange(StoreChange.Reset, "/", null);
    }

    /// <summary>
    /// Takes an in-memory snapshot of the store's files and folders, its root's and every
    /// share's, each file's read-only mark, each entry's owner and group and each link with it, and of
    /// <paramref name="metadataIndex"/>'s entries (ADR-0124 decision 3). Changes nothing, so publishes nothing. A file still being written is left out.
    /// </summary>
    /// <param name="metadataIndex">The store's object metadata index, copied too; null when the
    /// store has none.</param>
    /// <param name="cancellationToken">Cancels the wait for the index's lock.</param>
    /// <returns>The snapshot, which only this store restores.</returns>
    /// <exception cref="InvalidOperationException">The store, or the index, is on disk
    /// (<see cref="IsControllable"/> is false).</exception>
    public async Task<ContentStoreSnapshot> TakeSnapshotAsync(ObjectMetadataIndex? metadataIndex, CancellationToken cancellationToken)
    {
        var configured = RequireInMemory(metadataIndex);
        ObjectMetadataIndexContents? metadataContents = metadataIndex is null ? null : await metadataIndex.CaptureEntriesAsync(cancellationToken);
        return new ContentStoreSnapshot(
            this,
            [.. configured.Select(saved => (saved.FileSystem, saved.FileSystem.CaptureContents()))],
            metadataIndex,
            metadataContents,
            CaptureOwners(),
            CaptureLinks());
    }

    /// <summary>
    /// Replaces the store's files and folders, and the object metadata index the snapshot copied,
    /// with <paramref name="snapshot"/>'s (ADR-0124 decision 3). Live sessions are treated as
    /// <see cref="ResetAsync(ObjectMetadataIndex?, CancellationToken)"/> treats them. Publishes one
    /// <see cref="StoreChange.Restored"/> change named <c>/</c>.
    /// </summary>
    /// <param name="snapshot">A snapshot this store took.</param>
    /// <param name="cancellationToken">Cancels the wait for the index's lock, before anything
    /// changes.</param>
    /// <returns>A task that completes once the store is restored.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="snapshot"/> is null.</exception>
    /// <exception cref="ArgumentException"><paramref name="snapshot"/> was taken by another
    /// store.</exception>
    public async Task RestoreAsync(ContentStoreSnapshot snapshot, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(snapshot);
        if (!ReferenceEquals(snapshot.Store, this))
        {
            throw new ArgumentException("The snapshot was taken by another content store.", nameof(snapshot));
        }

        if (snapshot.MetadataIndex is not null)
        {
            await snapshot.MetadataIndex.ReplaceEntriesAsync(snapshot.MetadataContents!, cancellationToken);
        }

        foreach (var (fileSystem, contents) in snapshot.FileSystems)
        {
            fileSystem.ReplaceContents(contents);
        }

        ReplaceOwners(snapshot.Owners);
        ReplaceLinks(snapshot.Links);
        eventsAndFaults.PublishChange(StoreChange.Restored, "/", null);
    }

    private IReadOnlyList<(InMemoryContentFileSystem FileSystem, InMemoryContentFileSystemContents Contents)>? CaptureInMemoryContents()
    {
        IContentFileSystem[] fileSystems = [rootContainer.FileSystem, .. sharesByName.Values.Select(named => named.Container.FileSystem)];
        return Array.TrueForAll(fileSystems, fileSystem => fileSystem is InMemoryContentFileSystem)
            ? [.. fileSystems.Distinct(ReferenceEqualityComparer.Instance).Cast<InMemoryContentFileSystem>().Select(inMemory => (inMemory, inMemory.CaptureContents()))]
            : null;
    }

    private IReadOnlyList<(InMemoryContentFileSystem FileSystem, InMemoryContentFileSystemContents Contents)> RequireInMemory(ObjectMetadataIndex? metadataIndex) =>
        metadataIndex?.IndexPath is null && configuredContents is not null
            ? configuredContents
            : throw new InvalidOperationException(OnDiskMessage);

    /// <summary>
    /// Maps a request path as the test, the server's owner, sees it: every share is open to it
    /// whatever its <see cref="ContentShare.Grants"/> or <see cref="ContentShare.Schemes"/> say.
    /// </summary>
    /// <param name="requestPath">The path component of the request, still percent-encoded.</param>
    /// <returns>The resolved location and what is there, or the refusal and its reason. A refusal is a result, never an exception.</returns>
    public ContentPathMapping MapRequestPathForTheTest(string requestPath) =>
        Map(requestPath, TheTest, readsBucketNames: false);

    private ContentPathMapping MapForTheTest(string requestPath)
    {
        ContentPathMapping mapping = Map(requestPath, TheTest, readsBucketNames: false);
        return mapping.IsMapped
            ? mapping
            : throw new ArgumentException($"The request path is not one a request may name ({mapping.Refusal}).", nameof(requestPath));
    }

    // Creates each missing folder from the container's root down to directory, publishing each
    // one; false when a file is in the way, or the container's own folder is missing.
    private bool SeedFoldersDownTo(ContentPathMapping mapping, string directory)
    {
        IContentFileSystem fileSystem = FileSystemOf(mapping);
        ContentEntryKind kind = fileSystem.GetEntryKind(directory);
        if (kind != ContentEntryKind.None || IsContainerRoot(mapping, directory))
        {
            return kind == ContentEntryKind.Directory;
        }

        if (!SeedFoldersDownTo(mapping, ParentDirectoryOf(directory)))
        {
            return false;
        }

        fileSystem.CreateDirectory(directory);
        eventsAndFaults.PublishChange(StoreChange.Seeded, PublishedNameOf(mapping, directory), null);
        return true;
    }

    // ADR-0124 decision 3: after a reset every configured share and bucket is there as a folder.
    private void CreateConfiguredFolders()
    {
        foreach (var (_, container) in sharesByName.Values)
        {
            container.FileSystem.CreateDirectory(container.Root);
        }

        foreach (ContentBucket bucket in bucketsByName.Values)
        {
            ContentPathMapping mapping = MapForTheTest(bucket.ContentPath);
            if (!mapping.IsAnsweredAsAbsent && FileSystemOf(mapping).GetEntryKind(mapping.Location!) == ContentEntryKind.None)
            {
                FileSystemOf(mapping).CreateDirectory(mapping.Location!);
            }
        }
    }
}
