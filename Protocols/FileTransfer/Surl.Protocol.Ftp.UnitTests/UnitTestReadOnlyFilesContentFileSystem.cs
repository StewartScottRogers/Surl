using Surl.Content;

namespace Surl.Protocol.Ftp;

/// <summary>
/// The standard in-memory file system (<see cref="FtpTestExchange.StandardFileSystem"/>), with
/// uploads allowed, that reports the paths in <see cref="ReadOnlyPaths"/> as read-only files.
/// Reading, creating, deleting and renaming over a file go to the in-memory file system; every
/// other change is the interface's refusal.
/// </summary>
internal sealed class UnitTestReadOnlyFilesContentFileSystem : IContentFileSystem
{
    public InMemoryContentFileSystem Inner { get; } = FtpTestExchange.StandardFileSystem();

    public HashSet<string> ReadOnlyPaths { get; } = new(StringComparer.Ordinal);

    public ContentStore ContentStore() =>
        new(InMemoryContentFileSystem.RootPath, this, new ContentExposureOptions { AllowUploads = true });

    public void MarkReadOnly(string name) => ReadOnlyPaths.Add(Path.Join(InMemoryContentFileSystem.RootPath, name));

    public ContentEntryKind GetEntryKind(string path) => Inner.GetEntryKind(path);

    public string ResolveFinalPath(string path) => Inner.ResolveFinalPath(path);

    public long GetFileLength(string path) => Inner.GetFileLength(path);

    public DateTimeOffset GetLastWriteTimeUtc(string path) => Inner.GetLastWriteTimeUtc(path);

    public bool IsReadOnlyFile(string path) => ReadOnlyPaths.Contains(path);

    public Stream OpenFileForAsyncRead(string path) => Inner.OpenFileForAsyncRead(path);

    public IEnumerable<string> EnumerateDirectoryEntryNames(string path) => Inner.EnumerateDirectoryEntryNames(path);

    public Stream CreateFileForAsyncWrite(string path) => Inner.CreateFileForAsyncWrite(path);

    public void DeleteFile(string path) => Inner.DeleteFile(path);

    public void MoveFileReplacing(string source, string destination) => Inner.MoveFileReplacing(source, destination);
}
