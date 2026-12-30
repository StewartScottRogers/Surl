using System.Net;
using Surl.Protocol.Abstractions;

namespace Surl.Http2;

/// <summary>
/// A hand-written <see cref="IConnection"/> that reads its request from an
/// <see cref="InMemoryConnection"/> and, once that is read and <paramref name="failure"/> has
/// completed, throws <see cref="IOException"/> from the next read, as when the client resets the
/// connection.
/// </summary>
internal sealed class ReadFailingConnection(byte[] request, Task failure) : IConnection
{
    private readonly InMemoryConnection inner = new([request]);

    public EndPoint LocalEndPoint => inner.LocalEndPoint;

    public EndPoint RemoteEndPoint => inner.RemoteEndPoint;

    public TlsSession? TlsSession => null;

    public async ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken)
    {
        var read = await inner.ReadAsync(buffer, cancellationToken);
        if (read > 0)
        {
            return read;
        }

        await failure.WaitAsync(cancellationToken);

        throw new IOException("The connection was reset.");
    }

    public ValueTask WriteAsync(ReadOnlyMemory<byte> bytes, CancellationToken cancellationToken) => inner.WriteAsync(bytes, cancellationToken);

    public ValueTask CompleteWritesAsync(CancellationToken cancellationToken) => inner.CompleteWritesAsync(cancellationToken);

    public void Abort() => inner.Abort();

    public ValueTask<TlsSession> UpgradeToTlsAsync(CancellationToken cancellationToken) => inner.UpgradeToTlsAsync(cancellationToken);

    public ValueTask DisposeAsync() => inner.DisposeAsync();
}
