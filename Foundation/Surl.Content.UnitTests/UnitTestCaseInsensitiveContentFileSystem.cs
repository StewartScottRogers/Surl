namespace Surl.Content;

/// <summary>
/// An <see cref="IContentFileSystem"/> that behaves like a disk which ignores case (Windows, macOS):
/// it passes every call to another one with the path in lower case, so <c>team</c> and <c>TEAM</c>
/// name the same entry.
/// </summary>
internal sealed class UnitTestCaseInsensitiveContentFileSystem(IContentFileSystem inner) : IContentFileSystem
{
    public ContentEntryKind GetEntryKind(string path) => inner.GetEntryKind(Fold(path));

    // A disk that ignores case keeps the spelling it was asked about when no link is followed.
    public string ResolveFinalPath(string path)
    {
        string resolved = inner.ResolveFinalPath(Fold(path));
        return string.Equals(resolved, Fold(path), StringComparison.Ordinal) ? path : resolved;
    }

    public bool IsReadOnlyFile(string path) => inner.IsReadOnlyFile(Fold(path));

    public long GetFileLength(string path) => inner.GetFileLength(Fold(path));

    public DateTimeOffset GetLastWriteTimeUtc(string path) => inner.GetLastWriteTimeUtc(Fold(path));

    public Stream OpenFileForAsyncRead(string path) => inner.OpenFileForAsyncRead(Fold(path));

    public IEnumerable<string> EnumerateDirectoryEntryNames(string path) => inner.EnumerateDirectoryEntryNames(Fold(path));

    public Stream CreateFileForAsyncWrite(string path) => inner.CreateFileForAsyncWrite(Fold(path));

    public Stream OpenFileForAsyncReadWrite(string path) => inner.OpenFileForAsyncReadWrite(Fold(path));

    public void DeleteFile(string path) => inner.DeleteFile(Fold(path));

    public void MoveFileReplacing(string source, string destination) => inner.MoveFileReplacing(Fold(source), Fold(destination));

    public void MoveFileWithoutReplacing(string source, string destination) => inner.MoveFileWithoutReplacing(Fold(source), Fold(destination));

    public void SetLastWriteTimeUtc(string path, DateTimeOffset lastWriteTimeUtc) => inner.SetLastWriteTimeUtc(Fold(path), lastWriteTimeUtc);

    public void MoveDirectory(string source, string destination) => inner.MoveDirectory(Fold(source), Fold(destination));

    public void CreateDirectory(string path) => inner.CreateDirectory(Fold(path));

    public void RemoveEmptyDirectory(string path) => inner.RemoveEmptyDirectory(Fold(path));

    private static string Fold(string path) => path.ToLowerInvariant();
}
