using Surl.Content;
using Surl.Protocol.Abstractions;

namespace Surl.Composition.Stores;

public sealed partial class ComposedStores
{
    /// <summary>
    /// Writes a file into the content store as <see cref="ContentStore.SeedFileAsync"/> does.
    /// </summary>
    /// <param name="requestPath">Where the file goes, as a request path.</param>
    /// <param name="contents">The file's bytes, read to its end.</param>
    /// <param name="cancellationToken">Cancels the write.</param>
    /// <returns>Whether the file was written, not permitted, or too large.</returns>
    public Task<ContentUploadResult> SeedFileAsync(string requestPath, Stream contents, CancellationToken cancellationToken) =>
        ContentRegistration.SeedFileAsync(requestPath, contents, cancellationToken);

    /// <summary>
    /// Reads one file's exact bytes with its size, modification time and content type. A file past
    /// <see cref="MaxReadBytes"/> is refused, never cut short. Publishes nothing, asks no fault rule and works
    /// on a <c>--directory</c> store (ADR-0164, decisions 1 to 4).
    /// </summary>
    /// <param name="requestPath">The file's path, as a request path.</param>
    /// <param name="cancellationToken">Cancels the read.</param>
    /// <returns>The file; <see cref="ComposedReadOutcome.NotFound"/> for nothing, a folder, or a path under
    /// <c>/.surl</c> or hidden by the exposure options; <see cref="ComposedReadOutcome.TooLarge"/> past the bound;
    /// <see cref="ComposedReadOutcome.Refused"/> for a path a request may not name, such as one with <c>..</c>.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="requestPath"/> is <see langword="null"/>.</exception>
    /// <exception cref="IOException">The file cannot be read.</exception>
    public Task<ComposedReadResult<ComposedFileContents>> ReadFileAsync(string requestPath, CancellationToken cancellationToken) =>
        ContentRegistration.ReadFileAsync(requestPath, cancellationToken);

    /// <summary>
    /// Lists a folder's children in ordinal order of name, whatever the listing switch says. Publishes nothing and
    /// asks no fault rule (ADR-0164, decisions 1 to 4).
    /// </summary>
    /// <param name="requestPath">The folder's path, as a request path; <c>/</c> for the root.</param>
    /// <param name="afterName">The last name seen, or <see langword="null"/> to start at the first.</param>
    /// <param name="limit">The most children to return, 1 to 1000.</param>
    /// <param name="cancellationToken">Cancels the listing.</param>
    /// <returns>The page; <see cref="ComposedReadOutcome.NotFound"/> for nothing, a file, or a path under
    /// <c>/.surl</c>; <see cref="ComposedReadOutcome.Refused"/> for a limit outside 1 to 1000 or a path a request
    /// may not name.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="requestPath"/> is <see langword="null"/>.</exception>
    public ComposedReadResult<ComposedFolderPage> ListFolder(string requestPath, string? afterName, int limit, CancellationToken cancellationToken) =>
        ContentRegistration.ListFolder(requestPath, afterName, limit, cancellationToken);

    /// <summary>
    /// Deletes a file from the content store as <see cref="ContentStore.DeleteFileForTheTest"/> does:
    /// never consults the fault plan; publishes <see cref="StoreChange.Deleted"/>.
    /// </summary>
    /// <param name="requestPath">The file's path, as a request path.</param>
    /// <returns>Done, or Absent when no file is there.</returns>
    /// <exception cref="ArgumentException"><paramref name="requestPath"/> is a path a request may not name.</exception>
    public Task<ContentChangeResult> DeleteFileAsync(string requestPath) =>
        ContentRegistration.DeleteFileAsync(requestPath);

    /// <summary>
    /// Marks a stored file read-only, or writable again, as <see cref="ContentStore.SetFileReadOnlyForTheTest"/> does.
    /// </summary>
    /// <param name="requestPath">The file's path, as a request path.</param>
    /// <param name="isReadOnly"><see langword="true"/> to mark the file read-only, <see langword="false"/> to make it writable.</param>
    /// <returns>Done, or Absent when no file is there.</returns>
    /// <exception cref="ArgumentException"><paramref name="requestPath"/> is a path a request may not name.</exception>
    public Task<ContentChangeResult> SetFileReadOnlyAsync(string requestPath, bool isReadOnly) =>
        ContentRegistration.SetFileReadOnlyAsync(requestPath, isReadOnly);

    /// <summary>
    /// Sets the owner and group of a stored file or folder, as <see cref="ContentStore.SetOwnerForTheTest"/> does.
    /// </summary>
    /// <param name="requestPath">The entry's path, as a request path.</param>
    /// <param name="ownerId">The owner's ID.</param>
    /// <param name="groupId">The group's ID.</param>
    /// <returns>Done, Absent when nothing is there, or NotPermitted when the store records no more owners.</returns>
    /// <exception cref="ArgumentException"><paramref name="requestPath"/> is a path a request may not name.</exception>
    public Task<ContentChangeResult> SetFileOwnerAsync(string requestPath, uint ownerId, uint groupId) =>
        ContentRegistration.SetFileOwnerAsync(requestPath, ownerId, groupId);

    /// <summary>
    /// Makes a peer link in the content store, as <see cref="ContentStore.CreateLinkForTheTest"/> does.
    /// </summary>
    /// <param name="requestPath">Where the link goes, as a request path.</param>
    /// <param name="target">The target, absolute or relative to the link's folder.</param>
    /// <returns>What became of it.</returns>
    /// <exception cref="ArgumentException"><paramref name="requestPath"/> is a path a request may not name.</exception>
    public Task<ContentLinkResult> CreateFileLinkAsync(string requestPath, string target) =>
        ContentRegistration.CreateFileLinkAsync(requestPath, target);

    /// <summary>Reads the target of a peer link in the content store, as <see cref="ContentStore.ReadLinkForTheTest"/> does.</summary>
    /// <param name="requestPath">The link's path, as a request path.</param>
    /// <returns>The absolute request path it names; not found when no link is there, refused for a path a request may not name.</returns>
    public ComposedReadResult<string> ReadFileLink(string requestPath) => ContentRegistration.ReadFileLink(requestPath);
    /// <summary>
    /// Creates a folder in the content store as <see cref="ContentStore.SeedFolder"/> does.
    /// </summary>
    /// <param name="requestPath">Where the folder goes, as a request path.</param>
    /// <returns>Whether the folder was made, was there already, or is not permitted.</returns>
    public ContentChangeResult SeedFolder(string requestPath) => ContentRegistration.SeedFolder(requestPath);


    /// <summary>The content store, for the start and the tests.</summary>
    public ContentStore Content => ContentRegistration.Content;

    /// <summary>The content store's object metadata index, reset, snapshotted and restored with it.</summary>
    internal ObjectMetadataIndex MetadataIndex => ContentRegistration.MetadataIndex;

    private ContentStoreRegistration ContentRegistration => registry.GetStore<ContentStoreRegistration>();
}
