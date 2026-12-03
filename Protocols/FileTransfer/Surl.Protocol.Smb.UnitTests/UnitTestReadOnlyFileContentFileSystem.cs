using Surl.Content;

namespace Surl.Protocol.Smb;

/// <summary>
/// The standard file system with <c>/share/file.txt</c> read-only: from the start, or, with
/// <see cref="IsMarkedWhenAnUploadOpens"/>, only from the moment an upload's temporary file is
/// opened, so the commit finds a target made read-only after the open for writing.
/// </summary>
internal sealed class UnitTestReadOnlyFileContentFileSystem : IContentFileSystem
{
    private bool isMarked;

    public InMemoryContentFileSystem Inner { get; } = SmbTestExchange.StandardFileSystem();

    public bool IsMarkedWhenAnUploadOpens { get; init; }

    public ContentStore ContentStore() =>
        new(InMemoryContentFileSystem.RootPath, this, new ContentExposureOptions { AllowUploads = true });

    public bool IsReadOnlyFile(string path) =>
        (isMarked || !IsMarkedWhenAnUploadOpens) && path == Path.Join(InMemoryContentFileSystem.RootPath, "share", "file.txt");

    public ContentEntryKind GetEntryKind(string path) => Inner.GetEntryKind(path);

    public string ResolveFinalPath(string path) => Inner.ResolveFinalPath(path);

    public long GetFileLength(string path) => Inner.GetFileLength(path);

    public DateTimeOffset GetLastWriteTimeUtc(string path) => Inner.GetLastWriteTimeUtc(path);

    public Stream OpenFileForAsyncRead(string path) => Inner.OpenFileForAsyncRead(path);

    public IEnumerable<string> EnumerateDirectoryEntryNames(string path) => Inner.EnumerateDirectoryEntryNames(path);

    public Stream OpenFileForAsyncReadWrite(string path)
    {
        var stream = Inner.OpenFileForAsyncReadWrite(path);
        isMarked = true;
        return stream;
    }

    public void DeleteFile(string path) => Inner.DeleteFile(path);

    public void MoveFileReplacing(string source, string destination) => Inner.MoveFileReplacing(source, destination);
}
