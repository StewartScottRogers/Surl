using System.Net;
using Surl.Protocol.Abstractions;

namespace Surl.Extended.Protocol.Amqp1.UnitTests;

/// <summary>
/// An <see cref="InMemoryConnection"/> whose exchange is cancelled, as the engine cancels one it gives
/// up on at shutdown, the moment the server has read the last of the client's bytes: what the client
/// sent has been received, and the server has not yet acted on the end of it.
/// </summary>
internal sealed class ShutdownAfterLastByteConnection(IReadOnlyList<byte[]> chunks, CancellationTokenSource shutdown) : IConnection
{
    private readonly InMemoryConnection inner = new(chunks.Select(chunk => (ReadOnlyMemory<byte>)chunk));
    private int bytesLeft = chunks.Sum(chunk => chunk.Length);

    public EndPoint LocalEndPoint => inner.LocalEndPoint;

    public EndPoint RemoteEndPoint => inner.RemoteEndPoint;

    public TlsSession? TlsSession => inner.TlsSession;

    public async ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var read = await inner.ReadAsync(buffer, cancellationToken);
        bytesLeft -= read;
        if (bytesLeft == 0)
        {
            await shutdown.CancelAsync();
        }

        return read;
    }

    public ValueTask WriteAsync(ReadOnlyMemory<byte> bytes, CancellationToken cancellationToken) => inner.WriteAsync(bytes, cancellationToken);

    public ValueTask CompleteWritesAsync(CancellationToken cancellationToken) => inner.CompleteWritesAsync(cancellationToken);

    public void Abort() => inner.Abort();

    public ValueTask<TlsSession> UpgradeToTlsAsync(CancellationToken cancellationToken) => inner.UpgradeToTlsAsync(cancellationToken);

    public ValueTask DisposeAsync() => inner.DisposeAsync();
}
