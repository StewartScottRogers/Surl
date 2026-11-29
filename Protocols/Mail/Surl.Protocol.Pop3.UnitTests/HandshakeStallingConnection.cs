using System.Net;
using Surl.Protocol.Abstractions;

namespace Surl.Protocol.Pop3;

/// <summary>
/// An <see cref="IConnection"/> over an <see cref="InMemoryConnection"/> whose client never
/// finishes a TLS handshake:
/// <see cref="UpgradeToTlsAsync"/> waits until it is cancelled. Once its inbound bytes are read,
/// a read waits too.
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

    public ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken) =>
        inner.ReadAsync(buffer, cancellationToken);

    public ValueTask WriteAsync(ReadOnlyMemory<byte> bytes, CancellationToken cancellationToken) => inner.WriteAsync(bytes, cancellationToken);

    public ValueTask CompleteWritesAsync(CancellationToken cancellationToken) => inner.CompleteWritesAsync(cancellationToken);

    public void Abort() => inner.Abort();

    public async ValueTask<TlsSession> UpgradeToTlsAsync(CancellationToken cancellationToken)
    {
        UpgradeRequested = true;
        await Task.Delay(Timeout.Infinite, cancellationToken);
        throw new InvalidOperationException("An infinite delay ended without being cancelled.");
    }

    public ValueTask DisposeAsync() => inner.DisposeAsync();
}
