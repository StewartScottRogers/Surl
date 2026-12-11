using Surl.Content;

namespace Surl.Protocol.Ftp;

/// <summary>
/// The standard in-memory content file system, except that, when the test asks, reading a file's status,
/// opening a file to read it, and creating a file or a directory each throw <paramref name="failure"/>, as a
/// failing disk does. The failure carries whatever text the test plants in it.
/// </summary>
internal sealed class UnitTestPlantedFailureContentFileSystem(Exception failure) : IContentFileSystem
{
    private readonly InMemoryContentFileSystem inner = FtpTestExchange.StandardFileSystem();

    public bool StatusFails { get; init; }

    public bool ReadFails { get; init; }

    public bool CreateFails { get; init; }

    public ContentStore ContentStore() =>
        new(InMemoryContentFileSystem.RootPath, this, new ContentExposureOptions { AllowUploads = true });

    public ContentEntryKind GetEntryKind(string path) => inner.GetEntryKind(path);

    public string ResolveFinalPath(string path) => inner.ResolveFinalPath(path);

    public long GetFileLength(string path) => StatusFails ? throw failure : inner.GetFileLength(path);

    public DateTimeOffset GetLastWriteTimeUtc(string path) => inner.GetLastWriteTimeUtc(path);

    public Stream OpenFileForAsyncRead(string path) => ReadFails ? throw failure : inner.OpenFileForAsyncRead(path);

    public IEnumerable<string> EnumerateDirectoryEntryNames(string path) => inner.EnumerateDirectoryEntryNames(path);

    public Stream CreateFileForAsyncWrite(string path) => CreateFails ? throw failure : inner.CreateFileForAsyncWrite(path);

    public void DeleteFile(string path) => inner.DeleteFile(path);

    public void CreateDirectory(string path)
    {
        if (CreateFails)
        {
            throw failure;
        }

        inner.CreateDirectory(path);
    }
}
