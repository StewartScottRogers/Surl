using System.Net;
using Surl.Protocol.Abstractions;

namespace Surl.Protocol.Imap;

/// <summary>
/// An <see cref="InMemoryConnection"/> whose client never finishes a TLS handshake:
/// <see cref="UpgradeToTlsAsync"/> waits until it is cancelled. Once its inbound bytes are read,
/// a read waits too. Once the upgrade is requested the handshake never finishes, so, as the
/// production <c>StreamConnection</c> does after a cancelled upgrade, every later read, write and
/// completion of writes throws <see cref="IOException"/>.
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
        ThrowIfTheHandshakeDidNotFinish();
        return inner.ReadAsync(buffer, cancellationToken);
    }

    public ValueTask WriteAsync(ReadOnlyMemory<byte> bytes, CancellationToken cancellationToken)
    {
        ThrowIfTheHandshakeDidNotFinish();
        return inner.WriteAsync(bytes, cancellationToken);
    }

    public ValueTask CompleteWritesAsync(CancellationToken cancellationToken)
    {
        ThrowIfTheHandshakeDidNotFinish();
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

    private void ThrowIfTheHandshakeDidNotFinish()
    {
        if (UpgradeRequested)
        {
            throw new IOException("The TLS handshake did not finish; the connection is unusable.");
        }
    }
}
