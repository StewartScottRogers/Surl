using System.Net;
using Surl.Protocol.Abstractions;

namespace Surl.Protocol.Smtp;

/// <summary>
/// An <see cref="InMemoryConnection"/> whose client never finishes a TLS handshake:
/// <see cref="UpgradeToTlsAsync"/> waits until it is cancelled. Before the upgrade call, a read
/// past its inbound bytes waits. From the upgrade call on, a read, a write or completing writes
/// with a token not yet cancelled throws <see cref="IOException"/>, as the production connection
/// does once a handshake has started and not finished.
/// </summary>
internal sealed class HandshakeStallingConnection(IEnumerable<ReadOnlyMemory<byte>> inboundChunks) : IConnection
{
    private readonly InMemoryConnection inner = new(inboundChunks, peerHalfClosesWhenExhausted: false);

    public bool UpgradeRequested { get; private set; }

    public byte[] WrittenBytes => inner.WrittenBytes;

    public bool WritesCompleted => inner.WritesCompleted;

    public bool Aborted => inner.Aborted;

    public EndPoint LocalEndPoint => inner.LocalEndPoint;

    public EndPoint RemoteEndPoint => inner.RemoteEndPoint;

    public TlsSession? TlsSession => inner.TlsSession;

    public ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken)
    {
        ThrowIfUnusable(cancellationToken);
        return inner.ReadAsync(buffer, cancellationToken);
    }

    public ValueTask WriteAsync(ReadOnlyMemory<byte> bytes, CancellationToken cancellationToken)
    {
        ThrowIfUnusable(cancellationToken);
        return inner.WriteAsync(bytes, cancellationToken);
    }

    public ValueTask CompleteWritesAsync(CancellationToken cancellationToken)
    {
        ThrowIfUnusable(cancellationToken);
        return inner.CompleteWritesAsync(cancellationToken);
    }

    public void Abort() => inner.Abort();

    public async ValueTask<TlsSession> UpgradeToTlsAsync(CancellationToken cancellationToken)
    {
        UpgradeRequested = true;
        await Task.Delay(Timeout.Infinite, cancellationToken);
        throw new InvalidOperationException("An infinite delay ended without being cancelled.");
    }

    public ValueTask DisposeAsync() => inner.DisposeAsync();

    private void ThrowIfUnusable(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (UpgradeRequested)
        {
            throw new IOException("The TLS handshake did not finish; the connection is unusable.");
        }
    }
}
