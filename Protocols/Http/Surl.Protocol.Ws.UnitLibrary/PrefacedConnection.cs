using System.Net;
using Surl.Protocol.Abstractions;

namespace Surl.Protocol.Ws;

/// <summary>
/// A connection whose first bytes were already read, to tell the HTTP/2 client preface from an HTTP/1.1 request: those
/// bytes are returned first, everything else is the connection's own.
/// </summary>
internal sealed class PrefacedConnection(IConnection connection, ReadOnlyMemory<byte> alreadyRead) : IConnection
{
    private ReadOnlyMemory<byte> unreturned = alreadyRead;

    /// <inheritdoc/>
    public EndPoint LocalEndPoint => connection.LocalEndPoint;

    /// <inheritdoc/>
    public EndPoint RemoteEndPoint => connection.RemoteEndPoint;

    /// <inheritdoc/>
    public TlsSession? TlsSession => connection.TlsSession;

    /// <inheritdoc/>
    public ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken)
    {
        if (unreturned.IsEmpty || buffer.IsEmpty)
        {
            return connection.ReadAsync(buffer, cancellationToken);
        }

        cancellationToken.ThrowIfCancellationRequested();
        var count = Math.Min(unreturned.Length, buffer.Length);
        unreturned[..count].CopyTo(buffer);
        unreturned = unreturned[count..];

        return ValueTask.FromResult(count);
    }

    /// <inheritdoc/>
    public ValueTask<PeerWatchOutcome> WatchForPeerCloseAsync(int maxBufferedBytes, CancellationToken cancellationToken) =>
        connection.WatchForPeerCloseAsync(maxBufferedBytes, cancellationToken);

    /// <inheritdoc/>
    public ValueTask WriteAsync(ReadOnlyMemory<byte> bytes, CancellationToken cancellationToken) =>
        connection.WriteAsync(bytes, cancellationToken);

    /// <inheritdoc/>
    public ValueTask CompleteWritesAsync(CancellationToken cancellationToken) =>
        connection.CompleteWritesAsync(cancellationToken);

    /// <inheritdoc/>
    public void Abort() => connection.Abort();

    /// <inheritdoc/>
    public ValueTask<TlsSession> UpgradeToTlsAsync(CancellationToken cancellationToken) =>
        connection.UpgradeToTlsAsync(cancellationToken);

    /// <inheritdoc/>
    public ValueTask DisposeAsync() => connection.DisposeAsync();
}
