using Surl.Content;

namespace Surl.Extended.Protocol.AzureStorage;

/// <summary>
/// An in-memory content file system that reports one file read-only, as a file with the
/// read-only attribute on disk.
/// </summary>
/// <param name="inner">The file system every call is passed to.</param>
/// <param name="readOnlyFile">The location of the file reported read-only.</param>
internal sealed class UnitTestReadOnlyContentFileSystem(InMemoryContentFileSystem inner, string readOnlyFile) : IContentFileSystem
{
    public bool IsReadOnlyFile(string path) => path == readOnlyFile;

    public ContentEntryKind GetEntryKind(string path) => inner.GetEntryKind(path);

    public string ResolveFinalPath(string path) => inner.ResolveFinalPath(path);

    public long GetFileLength(string path) => inner.GetFileLength(path);

    public DateTimeOffset GetLastWriteTimeUtc(string path) => inner.GetLastWriteTimeUtc(path);

    public Stream OpenFileForAsyncRead(string path) => inner.OpenFileForAsyncRead(path);

    public IEnumerable<string> EnumerateDirectoryEntryNames(string path) => inner.EnumerateDirectoryEntryNames(path);

    public Stream CreateFileForAsyncWrite(string path) => inner.CreateFileForAsyncWrite(path);

    public Stream OpenFileForAsyncReadWrite(string path) => inner.OpenFileForAsyncReadWrite(path);

    public void DeleteFile(string path) => inner.DeleteFile(path);

    public void MoveFileReplacing(string source, string destination) => inner.MoveFileReplacing(source, destination);

    public void MoveFileWithoutReplacing(string source, string destination) => inner.MoveFileWithoutReplacing(source, destination);

    public void SetLastWriteTimeUtc(string path, DateTimeOffset lastWriteTimeUtc) => inner.SetLastWriteTimeUtc(path, lastWriteTimeUtc);

    public void MoveDirectory(string source, string destination) => inner.MoveDirectory(source, destination);

    public void CreateDirectory(string path) => inner.CreateDirectory(path);

    public void RemoveEmptyDirectory(string path) => inner.RemoveEmptyDirectory(path);
}
