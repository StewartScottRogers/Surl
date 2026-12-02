namespace Surl.Content;

/// <summary>
/// A hand-written <see cref="IContentFileSystem"/> over the in-memory one that does what a disk
/// does and the in-memory one does not: stamps a directory's last write time, with a clock that
/// moves one second a change, when an entry directly in it is made, removed or renamed.
/// </summary>
internal sealed class UnitTestDirectoryStampingContentFileSystem(InMemoryContentFileSystem inner) : IContentFileSystem
{
    private long changes;

    public bool RefusesSettingTimes { get; set; }

    public bool RefusesReadingTimes { get; set; }

    public ContentEntryKind GetEntryKind(string path) => inner.GetEntryKind(path);

    public string ResolveFinalPath(string path) => inner.ResolveFinalPath(path);

    public long GetFileLength(string path) => inner.GetFileLength(path);

    public DateTimeOffset GetLastWriteTimeUtc(string path) =>
        RefusesReadingTimes ? throw new IOException("The time cannot be read.") : inner.GetLastWriteTimeUtc(path);

    public Stream OpenFileForAsyncRead(string path) => inner.OpenFileForAsyncRead(path);

    public IEnumerable<string> EnumerateDirectoryEntryNames(string path) => inner.EnumerateDirectoryEntryNames(path);

    public Stream CreateFileForAsyncWrite(string path)
    {
        Stream stream = inner.CreateFileForAsyncWrite(path);
        StampParentOf(path);
        return stream;
    }

    public Stream OpenFileForAsyncReadWrite(string path)
    {
        Stream stream = inner.OpenFileForAsyncReadWrite(path);
        StampParentOf(path);
        return stream;
    }

    public void DeleteFile(string path)
    {
        inner.DeleteFile(path);
        StampParentOf(path);
    }

    public void MoveFileReplacing(string source, string destination)
    {
        inner.MoveFileReplacing(source, destination);
        StampParentOf(source);
        StampParentOf(destination);
    }

    public void MoveFileWithoutReplacing(string source, string destination)
    {
        inner.MoveFileWithoutReplacing(source, destination);
        StampParentOf(source);
        StampParentOf(destination);
    }

    public void SetLastWriteTimeUtc(string path, DateTimeOffset lastWriteTimeUtc)
    {
        if (RefusesSettingTimes)
        {
            throw new NotSupportedException("The time cannot be set.");
        }

        inner.SetLastWriteTimeUtc(path, lastWriteTimeUtc);
    }

    public void MoveDirectory(string source, string destination)
    {
        inner.MoveDirectory(source, destination);
        StampParentOf(source);
        StampParentOf(destination);
    }

    public void CreateDirectory(string path)
    {
        inner.CreateDirectory(path);
        StampParentOf(path);
    }

    public void RemoveEmptyDirectory(string path)
    {
        inner.RemoveEmptyDirectory(path);
        StampParentOf(path);
    }

    private void StampParentOf(string path)
    {
        string? parent = Path.GetDirectoryName(path);
        if (parent is not null && inner.GetEntryKind(parent) == ContentEntryKind.Directory)
        {
            changes++;
            inner.SetLastWriteTimeUtc(parent, new DateTimeOffset(2030, 1, 1, 0, 0, 0, TimeSpan.Zero).AddSeconds(changes));
        }
    }
}
