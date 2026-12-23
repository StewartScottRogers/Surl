using Surl.Content;

namespace Surl.Extended.Protocol.Mqtt5.UnitTests;

/// <summary>
/// An in-memory file system whose new files take no byte, once <see cref="HoldWrites"/> is called,
/// until <see cref="ReleaseWrites"/>: a message bus over it has a save under way for as long as a
/// test wants.
/// </summary>
internal sealed class UnitTestHeldWriteContentFileSystem(InMemoryContentFileSystem files) : IContentFileSystem
{
    private TaskCompletionSource released = Released();

    public void HoldWrites() => released = new(TaskCreationOptions.RunContinuationsAsynchronously);

    public void ReleaseWrites() => released.TrySetResult();

    public ContentEntryKind GetEntryKind(string path) => files.GetEntryKind(path);

    public string ResolveFinalPath(string path) => files.ResolveFinalPath(path);

    public long GetFileLength(string path) => files.GetFileLength(path);

    public DateTimeOffset GetLastWriteTimeUtc(string path) => files.GetLastWriteTimeUtc(path);

    public Stream OpenFileForAsyncRead(string path) => files.OpenFileForAsyncRead(path);

    public IEnumerable<string> EnumerateDirectoryEntryNames(string path) => files.EnumerateDirectoryEntryNames(path);

    public void CreateDirectory(string path) => files.CreateDirectory(path);

    public Stream CreateFileForAsyncWrite(string path) => new HeldStream(files.CreateFileForAsyncWrite(path), released.Task);

    public Stream OpenFileForAsyncReadWrite(string path) => new HeldStream(files.OpenFileForAsyncReadWrite(path), released.Task);

    public void DeleteFile(string path) => files.DeleteFile(path);

    public void MoveFileReplacing(string source, string destination) => files.MoveFileReplacing(source, destination);

    private static TaskCompletionSource Released()
    {
        var source = new TaskCompletionSource();
        source.SetResult();
        return source;
    }

    private sealed class HeldStream(Stream inner, Task released) : Stream
    {
        public override bool CanRead => inner.CanRead;

        public override bool CanSeek => inner.CanSeek;

        public override bool CanWrite => inner.CanWrite;

        public override long Length => inner.Length;

        public override long Position
        {
            get => inner.Position;
            set => inner.Position = value;
        }

        public override async ValueTask WriteAsync(ReadOnlyMemory<byte> buffer, CancellationToken cancellationToken = default)
        {
            await released.WaitAsync(cancellationToken);
            await inner.WriteAsync(buffer, cancellationToken);
        }

        public override Task WriteAsync(byte[] buffer, int offset, int count, CancellationToken cancellationToken) =>
            WriteAsync(buffer.AsMemory(offset, count), cancellationToken).AsTask();

        public override void Write(byte[] buffer, int offset, int count) => inner.Write(buffer, offset, count);

        public override int Read(byte[] buffer, int offset, int count) => inner.Read(buffer, offset, count);

        public override long Seek(long offset, SeekOrigin origin) => inner.Seek(offset, origin);

        public override void SetLength(long value) => inner.SetLength(value);

        public override void Flush() => inner.Flush();

        public override Task FlushAsync(CancellationToken cancellationToken) => inner.FlushAsync(cancellationToken);

        public override async ValueTask DisposeAsync()
        {
            await inner.DisposeAsync();
            await base.DisposeAsync();
        }
    }
}
