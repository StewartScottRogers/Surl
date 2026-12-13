namespace Surl.Protocol.Http;

// Keeps the first bytes written to it and drops the rest, so a request body past the bound is read through to its end
// (the connection stays in step) without being held. With a <paramref name="passthrough"/> every byte, kept or not, is also
// written on to it, so a body is recorded while its real consumer reads it (the passthrough is not disposed here).
internal sealed class CappedCaptureStream(int limit, Stream? passthrough = null) : Stream
{
    private readonly MemoryStream kept = new();

    public bool IsTruncated { get; private set; }

    public byte[] Content() => kept.ToArray();

    public override bool CanRead => false;

    public override bool CanSeek => false;

    public override bool CanWrite => true;

    public override long Length => kept.Length;

    public override long Position
    {
        get => kept.Length;
        set => throw new NotSupportedException();
    }

    public override void Write(byte[] buffer, int offset, int count) => Write(buffer.AsSpan(offset, count));

    public override void Write(ReadOnlySpan<byte> buffer)
    {
        var room = (int)Math.Max(0, limit - kept.Length);
        kept.Write(buffer[..Math.Min(room, buffer.Length)]);
        IsTruncated |= buffer.Length > room;
        passthrough?.Write(buffer);
    }

    public override async ValueTask WriteAsync(ReadOnlyMemory<byte> buffer, CancellationToken cancellationToken = default)
    {
        var room = (int)Math.Max(0, limit - kept.Length);
        kept.Write(buffer.Span[..Math.Min(room, buffer.Length)]);
        IsTruncated |= buffer.Length > room;
        if (passthrough is not null)
        {
            await passthrough.WriteAsync(buffer, cancellationToken);
        }
    }

    public override void Flush()
    {
    }

    public override int Read(byte[] buffer, int offset, int count) => throw new NotSupportedException();

    public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();

    public override void SetLength(long value) => throw new NotSupportedException();

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            kept.Dispose();
        }

        base.Dispose(disposing);
    }
}
