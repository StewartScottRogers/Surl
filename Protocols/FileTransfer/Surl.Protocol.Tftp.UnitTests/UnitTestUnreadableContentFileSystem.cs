using Surl.Content;

namespace Surl.Protocol.Tftp;

/// <summary>
/// An <see cref="IContentFileSystem"/> over another one that throws <paramref name="failure"/> when a file
/// is opened for reading, as a disk that fails after the content store has mapped a file name.
/// </summary>
internal sealed class UnitTestUnreadableContentFileSystem(IContentFileSystem inner, Exception failure) : IContentFileSystem
{
    public ContentEntryKind GetEntryKind(string path) => inner.GetEntryKind(path);

    public string ResolveFinalPath(string path) => inner.ResolveFinalPath(path);

    public long GetFileLength(string path) => inner.GetFileLength(path);

    public DateTimeOffset GetLastWriteTimeUtc(string path) => inner.GetLastWriteTimeUtc(path);

    public Stream OpenFileForAsyncRead(string path) => throw failure;

    public IEnumerable<string> EnumerateDirectoryEntryNames(string path) => inner.EnumerateDirectoryEntryNames(path);
}
