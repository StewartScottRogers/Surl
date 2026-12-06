using System.Net;
using System.Threading.Channels;
using Surl.Protocol.Abstractions;

namespace Surl.Extended.Protocol.Amqp1.UnitTests;

/// <summary>
/// An <see cref="IConnection"/> whose client sends bytes only when the test calls <see cref="Send"/>,
/// so a test can let the clock run between two frames. Writes go to the inner connection.
/// </summary>
internal sealed class GatedReadsConnection(InMemoryConnection inner) : IConnection
{
    private readonly Channel<byte[]> arrivals = Channel.CreateUnbounded<byte[]>();
    private byte[] leftover = [];
    private int readsStarted;

    /// <summary>How many reads the server has started.</summary>
    public int ReadsStarted => Volatile.Read(ref readsStarted);

    /// <summary>Every byte the server has written.</summary>
    public byte[] WrittenBytes => inner.WrittenBytes;

    /// <summary>Whether the server has finished writing.</summary>
    public bool WritesCompleted => inner.WritesCompleted;

    /// <summary>Hands the server bytes its next read returns.</summary>
    public void Send(byte[] bytes) => arrivals.Writer.TryWrite(bytes);

    public EndPoint LocalEndPoint => inner.LocalEndPoint;

    public EndPoint RemoteEndPoint => inner.RemoteEndPoint;

    public TlsSession? TlsSession => inner.TlsSession;

    public async ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken)
    {
        Interlocked.Increment(ref readsStarted);
        if (leftover.Length == 0)
        {
            leftover = await arrivals.Reader.ReadAsync(cancellationToken);
        }

        var count = Math.Min(buffer.Length, leftover.Length);
        leftover.AsMemory(0, count).CopyTo(buffer);
        leftover = leftover[count..];

        return count;
    }

    public ValueTask WriteAsync(ReadOnlyMemory<byte> bytes, CancellationToken cancellationToken) => inner.WriteAsync(bytes, cancellationToken);

    public ValueTask CompleteWritesAsync(CancellationToken cancellationToken) => inner.CompleteWritesAsync(cancellationToken);

    public void Abort() => inner.Abort();

    public ValueTask<TlsSession> UpgradeToTlsAsync(CancellationToken cancellationToken) => inner.UpgradeToTlsAsync(cancellationToken);

    public ValueTask DisposeAsync() => inner.DisposeAsync();
}
