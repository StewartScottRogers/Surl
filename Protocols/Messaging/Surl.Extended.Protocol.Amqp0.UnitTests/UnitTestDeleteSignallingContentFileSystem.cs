using Surl.Content;

namespace Surl.Extended.Protocol.Amqp0.UnitTests;

/// <summary>
/// An <see cref="IContentFileSystem"/> over an in-memory one that says when a file was first deleted. The bus deletes a
/// queue message's file as the last step of the save that removed it, after the queue index is replaced.
/// </summary>
internal sealed class UnitTestDeleteSignallingContentFileSystem : IContentFileSystem
{
    private readonly InMemoryContentFileSystem inner = new(new ManualTimeProvider());
    private readonly TaskCompletionSource fileDeleted = new(TaskCreationOptions.RunContinuationsAsynchronously);

    public Task FileDeleted => fileDeleted.Task;

    public ContentEntryKind GetEntryKind(string path) => inner.GetEntryKind(path);

    public string ResolveFinalPath(string path) => inner.ResolveFinalPath(path);

    public long GetFileLength(string path) => inner.GetFileLength(path);

    public DateTimeOffset GetLastWriteTimeUtc(string path) => inner.GetLastWriteTimeUtc(path);

    public Stream OpenFileForAsyncRead(string path) => inner.OpenFileForAsyncRead(path);

    public Stream OpenFileForAsyncReadWrite(string path) => inner.OpenFileForAsyncReadWrite(path);

    public IEnumerable<string> EnumerateDirectoryEntryNames(string path) => inner.EnumerateDirectoryEntryNames(path);

    public Stream CreateFileForAsyncWrite(string path) => inner.CreateFileForAsyncWrite(path);

    public void CreateDirectory(string path) => inner.CreateDirectory(path);

    public void MoveFileReplacing(string source, string destination) => inner.MoveFileReplacing(source, destination);

    public void DeleteFile(string path)
    {
        inner.DeleteFile(path);
        fileDeleted.TrySetResult();
    }
}
