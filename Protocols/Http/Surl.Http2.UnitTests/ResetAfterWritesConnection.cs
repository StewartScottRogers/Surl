using System.Net;
using Surl.Protocol.Abstractions;

namespace Surl.Http2;

/// <summary>
/// A hand-written <see cref="IConnection"/> that reads its request from an
/// <see cref="InMemoryConnection"/>, completes its first <paramref name="writesThatComplete"/>
/// writes and throws <see cref="IOException"/> on a later one, as when the client resets the
/// connection as the server writes a frame.
/// </summary>
internal sealed class ResetAfterWritesConnection(byte[] request, int writesThatComplete) : IConnection
{
    private readonly InMemoryConnection inner = new([request]);
    private int writeCount;

    public EndPoint LocalEndPoint => inner.LocalEndPoint;

    public EndPoint RemoteEndPoint => inner.RemoteEndPoint;

    public TlsSession? TlsSession => null;

    public ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken) => inner.ReadAsync(buffer, cancellationToken);

    public ValueTask WriteAsync(ReadOnlyMemory<byte> bytes, CancellationToken cancellationToken) =>
        ++writeCount <= writesThatComplete ? inner.WriteAsync(bytes, cancellationToken) : throw new IOException("The connection was reset.");

    public ValueTask CompleteWritesAsync(CancellationToken cancellationToken) => inner.CompleteWritesAsync(cancellationToken);

    public void Abort() => inner.Abort();

    public ValueTask<TlsSession> UpgradeToTlsAsync(CancellationToken cancellationToken) => inner.UpgradeToTlsAsync(cancellationToken);

    public ValueTask DisposeAsync() => inner.DisposeAsync();
}
