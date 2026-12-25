using System.Threading.Channels;

namespace Surl.TlsSrp;

/// <summary>
/// A connection whose bytes arrive when the test says: a read waits, cancellably, until <see cref="Arrive"/> has given
/// it something.
/// </summary>
internal sealed class UnitTestPausingStream : Stream
{
    private readonly Channel<byte[]> incoming = Channel.CreateUnbounded<byte[]>();
    private byte[] current = [];
    private int offset;

    public override bool CanRead => true;

    public override bool CanWrite => false;

    public override bool CanSeek => false;

    public override long Length => throw new NotSupportedException();

    public override long Position { get => throw new NotSupportedException(); set => throw new NotSupportedException(); }

    public void Arrive(ReadOnlySpan<byte> bytes) => incoming.Writer.TryWrite(bytes.ToArray());

    public override async ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default)
    {
        if (offset == current.Length)
        {
            current = await incoming.Reader.ReadAsync(cancellationToken);
            offset = 0;
        }

        var count = Math.Min(buffer.Length, current.Length - offset);
        current.AsMemory(offset, count).CopyTo(buffer);
        offset += count;
        return count;
    }

    public override int Read(byte[] buffer, int offset, int count) => throw new NotSupportedException();

    public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();

    public override void Flush()
    {
    }

    public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();

    public override void SetLength(long value) => throw new NotSupportedException();
}
