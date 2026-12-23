using Surl.Content;

namespace Surl.Extended.Protocol.Amqp0.UnitTests;

/// <summary>
/// An <see cref="IContentFileSystem"/> over an in-memory one whose new files take a while to write,
/// so an answer not held back for a save is written before the save has ended.
/// </summary>
internal sealed class UnitTestSlowWriteContentFileSystem : IContentFileSystem
{
    private readonly InMemoryContentFileSystem inner = new(new ManualTimeProvider());

    public ContentEntryKind GetEntryKind(string path) => inner.GetEntryKind(path);

    public string ResolveFinalPath(string path) => inner.ResolveFinalPath(path);

    public long GetFileLength(string path) => inner.GetFileLength(path);

    public DateTimeOffset GetLastWriteTimeUtc(string path) => inner.GetLastWriteTimeUtc(path);

    public Stream OpenFileForAsyncRead(string path) => inner.OpenFileForAsyncRead(path);

    public Stream OpenFileForAsyncReadWrite(string path) => inner.OpenFileForAsyncReadWrite(path);

    public IEnumerable<string> EnumerateDirectoryEntryNames(string path) => inner.EnumerateDirectoryEntryNames(path);

    public Stream CreateFileForAsyncWrite(string path) => new SlowWriteStream(inner.CreateFileForAsyncWrite(path));

    public void CreateDirectory(string path) => inner.CreateDirectory(path);

    public void MoveFileReplacing(string source, string destination) => inner.MoveFileReplacing(source, destination);

    public void DeleteFile(string path) => inner.DeleteFile(path);

    private sealed class SlowWriteStream(Stream written) : Stream
    {
        public override bool CanRead => false;

        public override bool CanSeek => false;

        public override bool CanWrite => true;

        public override long Length => written.Length;

        public override long Position { get => written.Position; set => written.Position = value; }

        public override void Flush() => written.Flush();

        public override int Read(byte[] buffer, int offset, int count) => throw new NotSupportedException();

        public override long Seek(long offset, SeekOrigin origin) => written.Seek(offset, origin);

        public override void SetLength(long value) => written.SetLength(value);

        public override void Write(byte[] buffer, int offset, int count) => written.Write(buffer, offset, count);

        public override async ValueTask WriteAsync(ReadOnlyMemory<byte> buffer, CancellationToken cancellationToken = default)
        {
            await Task.Delay(20, cancellationToken);
            await written.WriteAsync(buffer, cancellationToken);
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                written.Dispose();
            }

            base.Dispose(disposing);
        }
    }
}
