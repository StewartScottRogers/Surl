using Surl.Content;

namespace Surl.Protocol.Http;

/// <summary>
/// <paramref name="inner"/>, but <paramref name="directory"/> cannot be listed: listing it throws
/// <paramref name="failure"/>, or, with none, it is a directory only the first time it is asked
/// about, as one deleted between being looked up and being listed is.
/// </summary>
internal sealed class UnitTestUnlistableContentFileSystem(UnitTestInMemoryContentFileSystem inner, string directory, Exception? failure) : IContentFileSystem
{
    private bool isGone;

    public ContentEntryKind GetEntryKind(string path)
    {
        if (path != directory || failure is not null)
        {
            return inner.GetEntryKind(path);
        }

        var kind = isGone ? ContentEntryKind.None : ContentEntryKind.Directory;
        isGone = true;

        return kind;
    }

    public string ResolveFinalPath(string path) => inner.ResolveFinalPath(path);

    public long GetFileLength(string path) => inner.GetFileLength(path);

    public DateTimeOffset GetLastWriteTimeUtc(string path) => inner.GetLastWriteTimeUtc(path);

    public Stream OpenFileForAsyncRead(string path) => inner.OpenFileForAsyncRead(path);

    public IEnumerable<string> EnumerateDirectoryEntryNames(string path) => failure is null ? inner.EnumerateDirectoryEntryNames(path) : throw failure;
}
