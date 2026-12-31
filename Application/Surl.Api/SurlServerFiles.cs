using Surl.Composition;
using Surl.Composition.Stores;
using Surl.Content;
using Surl.Protocol.Abstractions;

namespace Surl.Api;

/// <summary>
/// A running <see cref="SurlServer"/>'s content store, as a test seeds it (ADR-0124, decision 3): the one store
/// <c>http</c>, <c>ftp</c>, <c>sftp</c> and the other file servers read and write. Thread-safe.
/// </summary>
public sealed class SurlServerFiles
{
    private readonly ComposedStores stores;

    private readonly Action throwIfStopped;

    internal SurlServerFiles(ComposedStores stores, Action throwIfStopped)
    {
        this.stores = stores;
        this.throwIfStopped = throwIfStopped;
    }

    /// <summary>
    /// Writes <paramref name="contents"/> at <paramref name="path"/> as an upload would, making any folder on the
    /// way and replacing a file there; the fault plan is not consulted. Publishes a
    /// <see cref="StoreChangedEvent"/> with <see cref="StoreChange.Seeded"/>.
    /// </summary>
    /// <param name="path">Where the file goes, as a request path such as <c>/reports/a.txt</c>.</param>
    /// <param name="contents">The file's bytes.</param>
    /// <param name="cancellationToken">Cancels the write.</param>
    /// <returns>A task that completes once the file is in the store.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="path"/> is null.</exception>
    /// <exception cref="ArgumentException"><paramref name="path"/> is one a request may not name, such as a relative path or one with a <c>..</c> segment.</exception>
    /// <exception cref="SurlSeedRefusedException">No client may write there (<c>NotPermitted</c>, such as a
    /// <c>.surl</c> path) or the file passes the size limit (<c>TooLarge</c>).</exception>
    public async Task PutAsync(string path, ReadOnlyMemory<byte> contents, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(path);
        using var stream = new MemoryStream(contents.ToArray(), writable: false);
        var result = await stores.SeedFileAsync(path, stream, cancellationToken);
        if (result != ContentUploadResult.Written)
        {
            throw new SurlSeedRefusedException(StoreKind.Content, result.ToString(), $"The file {path}");
        }
    }

    /// <summary>
    /// Deletes the file at <paramref name="path"/> as the test's own delete: no client permission is needed and the
    /// fault plan is not consulted. Publishes a <see cref="StoreChangedEvent"/> with <see cref="StoreChange.Deleted"/>.
    /// </summary>
    /// <remarks>
    /// Only the file goes. The folders on its path stay, empty or not, as a client's delete leaves them (ADR-0161
    /// decision 1), although <c>PutAsync</c> makes any folder that is missing; so deleting a folder's only file leaves
    /// the empty folder in a listing. <see cref="SurlServer.ResetAsync(CancellationToken)"/> (or restoring a snapshot) returns the
    /// content store to its configured state.
    /// </remarks>
    /// <param name="path">The file's request path, such as <c>/reports/a.txt</c>.</param>
    /// <returns>A task that completes once the file is gone.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="path"/> is null.</exception>
    /// <exception cref="ArgumentException"><paramref name="path"/> is one a request may not name, such as a relative path or one with a <c>..</c> segment.</exception>
    /// <exception cref="SurlSeedRefusedException">No file is there (<c>Absent</c>: nothing, a folder, or a hidden
    /// path).</exception>
    public async Task DeleteAsync(string path)
    {
        ArgumentNullException.ThrowIfNull(path);
        var result = await stores.DeleteFileAsync(path);
        if (result != ContentChangeResult.Done)
        {
            throw new SurlSeedRefusedException(StoreKind.Content, result.ToString(), $"Deleting the file {path}");
        }
    }

    /// <summary>
    /// Marks the file at <paramref name="path"/> read-only, or writable again (ADR-0198, decision 6), so a test can
    /// prove its client handles a refused upload: every protocol then refuses a write to it, while reads go on. The
    /// test's own change: it needs neither <c>--allow-uploads</c> nor write access to a share, and the fault plan is
    /// not consulted. Publishes a <see cref="StoreChangedEvent"/> with <see cref="StoreChange.MadeReadOnly"/> or
    /// <see cref="StoreChange.MadeWritable"/> each call, even when the file already was as asked.
    /// </summary>
    /// <remarks>
    /// A snapshot carries the mark and a restore puts it back; a reset returns each file to the mark it had in the
    /// configured state. <see cref="SurlFolderEntry.IsReadOnly"/> shows it in a listing.
    /// </remarks>
    /// <param name="path">The file's request path, such as <c>/reports/a.txt</c>.</param>
    /// <param name="isReadOnly"><see langword="true"/> to mark the file read-only, <see langword="false"/> to make it writable.</param>
    /// <returns>A task that completes once the file is marked.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="path"/> is null.</exception>
    /// <exception cref="ArgumentException"><paramref name="path"/> is one a request may not name, such as a relative path or one with a <c>..</c> segment.</exception>
    /// <exception cref="SurlSeedRefusedException">No file is there (<c>Absent</c>: nothing, a folder, or a hidden
    /// path).</exception>
    public async Task SetReadOnlyAsync(string path, bool isReadOnly)
    {
        ArgumentNullException.ThrowIfNull(path);
        var result = await stores.SetFileReadOnlyAsync(path, isReadOnly);
        if (result != ContentChangeResult.Done)
        {
            throw new SurlSeedRefusedException(StoreKind.Content, result.ToString(), $"Marking the file {path}");
        }
    }

    /// <summary>
    /// Sets the owner and group of the file or folder at <paramref name="path"/> (ADR-0241, decision 6), so a test can
    /// give its client an owner to read: SFTP's <c>STAT</c> and listings and FTP's <c>LIST</c> report it. A record
    /// only, never an access check. The test's own change: it needs neither <c>--allow-uploads</c> nor write access to
    /// a share, and the fault plan is not consulted. Publishes a <see cref="StoreChangedEvent"/> with
    /// <see cref="StoreChange.OwnerChanged"/> each call, even when the entry already had that owner and group.
    /// </summary>
    /// <remarks>
    /// Both IDs are 0 until set. A snapshot carries them and a restore puts them back; a reset returns those of the
    /// configured state. <see cref="SurlFolderEntry.OwnerId"/> and <see cref="SurlFolderEntry.GroupId"/> show them in a
    /// listing.
    /// </remarks>
    /// <param name="path">The entry's request path, such as <c>/reports/a.txt</c>.</param>
    /// <param name="ownerId">The owner's ID.</param>
    /// <param name="groupId">The group's ID.</param>
    /// <returns>A task that completes once the owner is recorded.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="path"/> is null.</exception>
    /// <exception cref="ArgumentException"><paramref name="path"/> is one a request may not name, such as a relative path or one with a <c>..</c> segment.</exception>
    /// <exception cref="SurlSeedRefusedException">Nothing is there (<c>Absent</c>), or the store records no more owners
    /// (<c>NotPermitted</c>).</exception>
    public async Task SetOwnerAsync(string path, uint ownerId, uint groupId)
    {
        ArgumentNullException.ThrowIfNull(path);
        var result = await stores.SetFileOwnerAsync(path, ownerId, groupId);
        if (result != ContentChangeResult.Done)
        {
            throw new SurlSeedRefusedException(StoreKind.Content, result.ToString(), $"Setting the owner of {path}");
        }
    }

    /// <summary>
    /// Makes a peer link at <paramref name="path"/> naming <paramref name="target"/> (ADR-0242, decision 9), so a test
    /// can give its client one to read or follow: the record SFTP's <c>SYMLINK</c> makes, never a link on the host. The
    /// test's own change: it needs neither <c>--allow-uploads</c> nor write access to a share, and the fault plan is not
    /// consulted, but <see cref="SurlServerOptions.AllowPeerLinks"/> must be on. Publishes a
    /// <see cref="StoreChangedEvent"/> with <see cref="StoreChange.LinkCreated"/> and no exchange.
    /// </summary>
    /// <remarks>
    /// The target is judged as text only, never looked up, so it may dangle; a relative one is read from the link's own
    /// folder. A snapshot carries links, a restore puts them back and a reset returns those of the configured state.
    /// </remarks>
    /// <param name="path">Where the link goes, as a request path such as <c>/reports/latest</c>.</param>
    /// <param name="target">The request path it names, such as <c>/reports/a.txt</c>.</param>
    /// <returns>A task that completes once the link is made.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="path"/> or <paramref name="target"/> is null.</exception>
    /// <exception cref="ArgumentException"><paramref name="path"/> is one a request may not name, such as a relative path or one with a <c>..</c> segment.</exception>
    /// <exception cref="SurlSeedRefusedException">No link was made: peer links are off (<c>LinksOff</c>), the path is
    /// hidden or ends in <c>/</c> (<c>NotPermitted</c>), no folder holds it (<c>NoSuchDirectory</c>), something is there
    /// (<c>Exists</c>), the target is one a link may not have (<c>RefusedTarget</c>), or the store keeps no more links
    /// (<c>TooManyLinks</c>).</exception>
    public async Task CreateLinkAsync(string path, string target)
    {
        ArgumentNullException.ThrowIfNull(path);
        ArgumentNullException.ThrowIfNull(target);
        var result = await stores.CreateFileLinkAsync(path, target);
        if (result != ContentLinkResult.Created)
        {
            throw new SurlSeedRefusedException(StoreKind.Content, result.ToString(), $"Making a link at {path}");
        }
    }

    /// <summary>
    /// Reads the target of the peer link at <paramref name="path"/>: the absolute request path the store kept, whether
    /// or not anything is there. Publishes nothing and asks no fault rule.
    /// </summary>
    /// <param name="path">The link's path, as a request path.</param>
    /// <param name="cancellationToken">Cancels the read.</param>
    /// <returns>The target.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="path"/> is null.</exception>
    /// <exception cref="SurlNotFoundException">No link is there; while peer links are off, none ever is.</exception>
    /// <exception cref="SurlReadRefusedException">The path is one a request may not name.</exception>
    /// <exception cref="ObjectDisposedException">The server was stopped.</exception>
    public Task<string> ReadLinkAsync(string path, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(path);
        throwIfStopped();
        cancellationToken.ThrowIfCancellationRequested();
        return SurlReadResults.Completed(() => SurlReadResults.ValueOrThrow(stores.ReadFileLink(path)));
    }
    /// <summary>
    /// Reads the file at <paramref name="path"/>: its exact bytes, size, modification time and content type.
    /// Reads as the server's owner, whatever share access says: a share closed to clients by <c>ShareAccess</c> is read as it is.
    /// Publishes nothing, asks no fault rule, and works on a <c>DataDirectory</c> server (ADR-0164, decisions 1 to 4).
    /// </summary>
    /// <param name="path">The file's request path, such as <c>/reports/a.txt</c>.</param>
    /// <param name="cancellationToken">Cancels the read.</param>
    /// <returns>The file.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="path"/> is null.</exception>
    /// <exception cref="SurlNotFoundException">No file is there: nothing, a folder, or a hidden path such as one under <c>.surl</c>.</exception>
    /// <exception cref="SurlReadRefusedException">The file is past 16 MiB, or the path is one a request may not name.</exception>
    /// <exception cref="ObjectDisposedException">The server was stopped.</exception>
    public async Task<SurlFileContents> ReadAsync(string path, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(path);
        throwIfStopped();
        var file = SurlReadResults.ValueOrThrow(await stores.ReadFileAsync(path, cancellationToken));
        return new SurlFileContents(file.Bytes, file.ByteCount, file.ModifiedAt, file.ContentType);
    }

    /// <summary>
    /// Lists the children of the folder at <paramref name="path"/> in ordinal order of name, one page at a time.
    /// Lists as the server's owner, whatever share access says: a share closed to clients by <c>ShareAccess</c> is listed as it is.
    /// Publishes nothing and asks no fault rule (ADR-0164, decisions 1 to 4).
    /// </summary>
    /// <param name="path">The folder's request path; <c>/</c> for the root.</param>
    /// <param name="afterName">The last name seen, or null to start at the first.</param>
    /// <param name="limit">The most children to return, 1 to 1000.</param>
    /// <param name="cancellationToken">Cancels the listing.</param>
    /// <returns>The page.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="path"/> is null.</exception>
    /// <exception cref="SurlNotFoundException">No folder is there.</exception>
    /// <exception cref="SurlReadRefusedException">The limit is outside 1 to 1000, or the path is one a request may not name.</exception>
    /// <exception cref="ObjectDisposedException">The server was stopped.</exception>
    public Task<SurlFolderPage> ListAsync(string path, string? afterName = null, int limit = 100, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(path);
        throwIfStopped();
        return SurlReadResults.Completed(() =>
        {
            var page = SurlReadResults.ValueOrThrow(stores.ListFolder(path, afterName, limit, cancellationToken));
            return new SurlFolderPage([.. page.Entries.Select(entry => new SurlFolderEntry(entry.Name, entry.IsFolder, entry.ByteCount) { IsReadOnly = entry.IsReadOnly, OwnerId = entry.OwnerId, GroupId = entry.GroupId })], page.HasMore);
        });
    }
}
