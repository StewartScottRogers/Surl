using Surl.Content;

namespace Surl.Protocol.Smb;

/// <summary>
/// The standard in-memory content file system, except that opening a file to read it, opening an upload's
/// temporary file, and renaming it over its target each throw <paramref name="failure"/> when the test asks,
/// as a failing disk does. The failure carries whatever text the test plants in it.
/// </summary>
internal sealed class UnitTestPlantedFailureContentFileSystem(Exception failure) : IContentFileSystem
{
    private readonly InMemoryContentFileSystem inner = SmbTestExchange.StandardFileSystem();

    public bool ReadFails { get; init; }

    public bool UploadOpenFails { get; init; }

    public bool RenameFails { get; init; }

    public ContentStore ContentStore() =>
        new(InMemoryContentFileSystem.RootPath, this, new ContentExposureOptions { AllowUploads = true });

    public ContentEntryKind GetEntryKind(string path) => inner.GetEntryKind(path);

    public string ResolveFinalPath(string path) => inner.ResolveFinalPath(path);

    public long GetFileLength(string path) => inner.GetFileLength(path);

    public DateTimeOffset GetLastWriteTimeUtc(string path) => inner.GetLastWriteTimeUtc(path);

    public Stream OpenFileForAsyncRead(string path) => ReadFails ? throw failure : inner.OpenFileForAsyncRead(path);

    public IEnumerable<string> EnumerateDirectoryEntryNames(string path) => inner.EnumerateDirectoryEntryNames(path);

    public Stream OpenFileForAsyncReadWrite(string path) => UploadOpenFails ? throw failure : inner.OpenFileForAsyncReadWrite(path);

    public void DeleteFile(string path) => inner.DeleteFile(path);

    public void MoveFileReplacing(string source, string destination)
    {
        if (RenameFails)
        {
            throw failure;
        }

        inner.MoveFileReplacing(source, destination);
    }
}
