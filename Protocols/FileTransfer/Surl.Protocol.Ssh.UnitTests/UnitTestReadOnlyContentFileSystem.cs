using Surl.Content;

namespace Surl.Protocol.Ssh;

/// <summary>
/// An in-memory content file system that behaves as <paramref name="inner"/> does, except that it
/// reports the file named <paramref name="readOnlyName"/> in the root as read-only. Like the
/// in-memory file system it only reports the mark; the content store enforces it (ADR-0198).
/// </summary>
internal sealed class UnitTestReadOnlyContentFileSystem(InMemoryContentFileSystem inner, string readOnlyName) : IContentFileSystem
{
    private readonly string readOnlyPath = Path.Join(InMemoryContentFileSystem.RootPath, readOnlyName);

    /// <summary>Whether the named file is reported read-only now; a test changes it to move the mark.</summary>
    public bool IsMarked { get; set; } = true;

    public bool IsReadOnlyFile(string path) => IsMarked && string.Equals(path, readOnlyPath, StringComparison.Ordinal);

    public ContentEntryKind GetEntryKind(string path) => inner.GetEntryKind(path);

    public string ResolveFinalPath(string path) => inner.ResolveFinalPath(path);

    public long GetFileLength(string path) => inner.GetFileLength(path);

    public DateTimeOffset GetLastWriteTimeUtc(string path) => inner.GetLastWriteTimeUtc(path);

    public Stream OpenFileForAsyncRead(string path) => inner.OpenFileForAsyncRead(path);

    public IEnumerable<string> EnumerateDirectoryEntryNames(string path) => inner.EnumerateDirectoryEntryNames(path);

    public Stream OpenFileForAsyncReadWrite(string path) => inner.OpenFileForAsyncReadWrite(path);

    public void DeleteFile(string path) => inner.DeleteFile(path);

    public void MoveFileReplacing(string source, string destination) => inner.MoveFileReplacing(source, destination);

    public void MoveFileWithoutReplacing(string source, string destination) => inner.MoveFileWithoutReplacing(source, destination);

    public void SetLastWriteTimeUtc(string path, DateTimeOffset lastWriteTimeUtc) => inner.SetLastWriteTimeUtc(path, lastWriteTimeUtc);

    public void CreateDirectory(string path) => inner.CreateDirectory(path);

    public void RemoveEmptyDirectory(string path) => inner.RemoveEmptyDirectory(path);
}
