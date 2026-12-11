using Surl.Content;
using Surl.Protocol.Abstractions;

namespace Surl.Composition.Stores;

/// <summary>
/// The <see cref="IStoreFolder"/> a store loads and saves through (ADR-0200, decision 2): a folder of
/// an <see cref="IContentFileSystem"/> rooted at <c>&lt;data directory&gt;/.surl/&lt;folder&gt;</c>, or
/// the <c>.surl</c> folder itself, read-only, for a store's <see cref="StoreLoadContext.StateRoot"/>.
/// </summary>
/// <remarks>
/// A path is relative and <c>/</c>-separated. A path with an empty segment (so also a leading or trailing
/// <c>/</c>), a <c>.</c> or <c>..</c> segment, or a segment holding <c>\</c> or <c>:</c> is refused with
/// <see cref="ArgumentException"/> before anything is read or written, so a store cannot leave its folder.
/// A write goes to a temporary file beside the target, then replaces it; a write that fails deletes the
/// temporary file and leaves the target as it was.
/// </remarks>
internal sealed class ContentFileSystemStoreFolder : IStoreFolder
{
    /// <summary>The name of the folder under the data directory that holds every store's files: <c>.surl</c>.</summary>
    public const string StateFolderName = ".surl";

    private const string TemporaryFilePrefix = ".surl-write-";

    private readonly IContentFileSystem fileSystem;
    private readonly string rootPath;
    private readonly bool isReadOnly;

    private ContentFileSystemStoreFolder(IContentFileSystem fileSystem, string rootPath, bool isDurable, bool isReadOnly)
    {
        this.fileSystem = fileSystem;
        this.rootPath = rootPath;
        IsDurable = isDurable;
        this.isReadOnly = isReadOnly;
        Description = rootPath;
    }

    /// <inheritdoc/>
    public bool IsDurable { get; }

    /// <inheritdoc/>
    public string Description { get; }

    /// <summary>The file system the folder is on, so a store whose domain object writes its own files can keep writing to them.</summary>
    public IContentFileSystem FileSystem => fileSystem;

    /// <summary>The full path of the folder on <see cref="FileSystem"/>.</summary>
    public string RootPath => rootPath;

    /// <summary>
    /// Creates the folder a store named <paramref name="folderName"/> persists in:
    /// <c>&lt;data directory&gt;/.surl/&lt;folderName&gt;</c>, readable and writable.
    /// </summary>
    /// <param name="fileSystem">The seam every read and write goes through.</param>
    /// <param name="dataDirectory">The data directory (<c>--directory</c>), or the in-memory file system's root.</param>
    /// <param name="folderName">The store's folder name under <c>.surl</c>.</param>
    /// <param name="isDurable">Whether <paramref name="fileSystem"/> is the disk, so what is written outlives the process.</param>
    /// <returns>The folder.</returns>
    /// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException"><paramref name="dataDirectory"/> or <paramref name="folderName"/> is empty.</exception>
    public static ContentFileSystemStoreFolder ForStore(
        IContentFileSystem fileSystem, string dataDirectory, string folderName, bool isDurable)
    {
        ArgumentNullException.ThrowIfNull(fileSystem);
        ArgumentException.ThrowIfNullOrEmpty(dataDirectory);
        ArgumentException.ThrowIfNullOrEmpty(folderName);
        if (folderName.Split('/').Any(IsRefusedSegment))
        {
            throw new ArgumentException($"The folder name '{folderName}' is not one folder under .surl.", nameof(folderName));
        }

        return new(fileSystem, Path.Join(dataDirectory, StateFolderName, folderName), isDurable, isReadOnly: false);
    }

    /// <summary>
    /// Creates the <c>.surl</c> folder itself, read-only: <see cref="WriteReplacingAsync"/> and
    /// <see cref="DeleteAsync"/> throw <see cref="NotSupportedException"/>.
    /// </summary>
    /// <param name="fileSystem">The seam every read goes through.</param>
    /// <param name="dataDirectory">The data directory (<c>--directory</c>), or the in-memory file system's root.</param>
    /// <param name="isDurable">Whether <paramref name="fileSystem"/> is the disk.</param>
    /// <returns>The read-only folder.</returns>
    /// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException"><paramref name="dataDirectory"/> is empty.</exception>
    public static ContentFileSystemStoreFolder ForStateRoot(
        IContentFileSystem fileSystem, string dataDirectory, bool isDurable)
    {
        ArgumentNullException.ThrowIfNull(fileSystem);
        ArgumentException.ThrowIfNullOrEmpty(dataDirectory);
        return new(fileSystem, Path.Join(dataDirectory, StateFolderName), isDurable, isReadOnly: true);
    }

    /// <inheritdoc/>
    public Task<Stream?> OpenReadAsync(string path, CancellationToken cancellationToken)
    {
        string fullPath = FullPathOf(path);
        Stream? stream = fileSystem.GetEntryKind(fullPath) == ContentEntryKind.File
            ? fileSystem.OpenFileForAsyncRead(fullPath)
            : null;
        return Task.FromResult(stream);
    }

    /// <inheritdoc/>
    /// <exception cref="NotSupportedException">The folder is the read-only <c>.surl</c> folder.</exception>
    public async Task WriteReplacingAsync(string path, ReadOnlyMemory<byte> bytes, CancellationToken cancellationToken)
    {
        RequireWritable();
        string fullPath = FullPathOf(path);
        string folderPath = Path.GetDirectoryName(fullPath)!;
        string temporaryPath = Path.Join(folderPath, TemporaryFilePrefix + Guid.NewGuid().ToString("N"));
        fileSystem.CreateDirectory(folderPath);
        try
        {
            await using (var stream = fileSystem.CreateFileForAsyncWrite(temporaryPath))
            {
                await stream.WriteAsync(bytes, cancellationToken);
            }

            fileSystem.MoveFileReplacing(temporaryPath, fullPath);
        }
        catch
        {
            if (fileSystem.GetEntryKind(temporaryPath) == ContentEntryKind.File)
            {
                fileSystem.DeleteFile(temporaryPath);
            }

            throw;
        }
    }

    /// <inheritdoc/>
    /// <exception cref="NotSupportedException">The folder is the read-only <c>.surl</c> folder.</exception>
    public Task DeleteAsync(string path, CancellationToken cancellationToken)
    {
        RequireWritable();
        string fullPath = FullPathOf(path);
        if (fileSystem.GetEntryKind(fullPath) == ContentEntryKind.File)
        {
            fileSystem.DeleteFile(fullPath);
        }

        return Task.CompletedTask;
    }

    /// <inheritdoc/>
    public Task<IReadOnlyList<string>> ListAsync(string folder, CancellationToken cancellationToken)
    {
        string folderPath = folder.Length == 0 ? rootPath : FullPathOf(folder);
        IReadOnlyList<string> names = fileSystem.GetEntryKind(folderPath) == ContentEntryKind.Directory
            ? [.. fileSystem.EnumerateDirectoryEntryNames(folderPath).Order(StringComparer.Ordinal)]
            : [];
        return Task.FromResult(names);
    }

    private void RequireWritable()
    {
        if (isReadOnly)
        {
            throw new NotSupportedException($"The folder {Description} is read-only.");
        }
    }

    private string FullPathOf(string path)
    {
        ArgumentNullException.ThrowIfNull(path);
        string[] segments = path.Split('/');
        if (segments.Any(IsRefusedSegment))
        {
            throw new ArgumentException(
                $"The path '{path}' is not relative, '/'-separated and free of empty, '.' and '..' segments.", nameof(path));
        }

        return Path.Join([rootPath, .. segments]);
    }

    private static bool IsRefusedSegment(string segment) =>
        segment.Length == 0 || segment is "." or ".." || segment.AsSpan().IndexOfAny('\\', ':') >= 0;
}
