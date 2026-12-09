using Surl.Content;
using Surl.Protocol.Abstractions;

namespace Surl.Composition;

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
        contentRegistration.SeedFileAsync(requestPath, contents, cancellationToken);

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
        ContentStoreRegistration.ReadFileAsync(content, requestPath, cancellationToken);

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
        ContentStoreRegistration.ListFolder(content, requestPath, afterName, limit, cancellationToken);

    /// <summary>
    /// Deletes a file from the content store as <see cref="ContentStore.DeleteFileForTheTest"/> does:
    /// never consults the fault plan; publishes <see cref="StoreChange.Deleted"/>.
    /// </summary>
    /// <param name="requestPath">The file's path, as a request path.</param>
    /// <returns>Done, or Absent when no file is there.</returns>
    /// <exception cref="ArgumentException"><paramref name="requestPath"/> is a path a request may not name.</exception>
    public Task<ContentChangeResult> DeleteFileAsync(string requestPath) =>
        Task.FromResult(content.DeleteFileForTheTest(requestPath));

    /// <summary>
    /// Marks a stored file read-only, or writable again, as <see cref="ContentStore.SetFileReadOnlyForTheTest"/> does.
    /// </summary>
    /// <param name="requestPath">The file's path, as a request path.</param>
    /// <param name="isReadOnly"><see langword="true"/> to mark the file read-only, <see langword="false"/> to make it writable.</param>
    /// <returns>Done, or Absent when no file is there.</returns>
    /// <exception cref="ArgumentException"><paramref name="requestPath"/> is a path a request may not name.</exception>
    public Task<ContentChangeResult> SetFileReadOnlyAsync(string requestPath, bool isReadOnly) =>
        Task.FromResult(content.SetFileReadOnlyForTheTest(requestPath, isReadOnly));

    /// <summary>
    /// Creates a folder in the content store as <see cref="ContentStore.SeedFolder"/> does.
    /// </summary>
    /// <param name="requestPath">Where the folder goes, as a request path.</param>
    /// <returns>Whether the folder was made, was there already, or is not permitted.</returns>
    public ContentChangeResult SeedFolder(string requestPath) => content.SeedFolder(requestPath);

    /// <summary>The content store, for the tests.</summary>
    internal ContentStore Content => content;

    /// <summary>The content store's object metadata index, reset, snapshotted and restored with it.</summary>
    internal ObjectMetadataIndex MetadataIndex { get; }

    private ContentStoreRegistration contentRegistration = null!;

    private ContentStoreRegistration ContentRegistration() => contentRegistration = new(content, MetadataIndex);
}
