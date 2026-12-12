using Surl.Content;

namespace Surl.Protocol.Http;

/// <summary>
/// An <see cref="IContentFileSystem"/> that passes every call to <c>inner</c> and reports the
/// paths given to <see cref="MarkReadOnly"/> read-only, so a test can mark a file before or
/// during an upload.
/// </summary>
internal sealed class UnitTestReadOnlyMarkingContentFileSystem(IContentFileSystem inner) : IContentFileSystem
{
    private readonly HashSet<string> readOnlyPaths = new(StringComparer.Ordinal);

    /// <summary>When set, renaming a file over another throws it, as a file system that refuses access does.</summary>
    public Exception? MoveFailure { get; set; }

    public void MarkReadOnly(string path)
    {
        lock (readOnlyPaths)
        {
            readOnlyPaths.Add(path);
        }
    }

    public bool IsReadOnlyFile(string path)
    {
        lock (readOnlyPaths)
        {
            return readOnlyPaths.Contains(path);
        }
    }

    public ContentEntryKind GetEntryKind(string path) => inner.GetEntryKind(path);

    public string ResolveFinalPath(string path) => inner.ResolveFinalPath(path);

    public long GetFileLength(string path) => inner.GetFileLength(path);

    public DateTimeOffset GetLastWriteTimeUtc(string path) => inner.GetLastWriteTimeUtc(path);

    public Stream OpenFileForAsyncRead(string path) => inner.OpenFileForAsyncRead(path);

    public IEnumerable<string> EnumerateDirectoryEntryNames(string path) => inner.EnumerateDirectoryEntryNames(path);

    public Stream CreateFileForAsyncWrite(string path) => inner.CreateFileForAsyncWrite(path);

    public Stream OpenFileForAsyncReadWrite(string path) => inner.OpenFileForAsyncReadWrite(path);

    public void DeleteFile(string path) => inner.DeleteFile(path);

    public void MoveFileReplacing(string source, string destination)
    {
        if (MoveFailure is not null)
        {
            throw MoveFailure;
        }

        inner.MoveFileReplacing(source, destination);
    }

    public void MoveFileWithoutReplacing(string source, string destination) => inner.MoveFileWithoutReplacing(source, destination);

    public void SetLastWriteTimeUtc(string path, DateTimeOffset lastWriteTimeUtc) => inner.SetLastWriteTimeUtc(path, lastWriteTimeUtc);

    public void MoveDirectory(string source, string destination) => inner.MoveDirectory(source, destination);

    public void CreateDirectory(string path) => inner.CreateDirectory(path);

    public void RemoveEmptyDirectory(string path) => inner.RemoveEmptyDirectory(path);
}
