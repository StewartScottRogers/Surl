using System.Net;
using Surl.Protocol.Abstractions;

namespace Surl.Protocol.HttpProxy;

/// <summary>
/// A connection that, once <c>abandonment</c> is cancelled, refuses every write and the
/// completion of writes, and does everything else as the connection itself does: what the HTTPS
/// proxy hands <see cref="Surl.Http2.Http2ConnectionServer"/>, so that nothing follows a limit's
/// answer given up on, neither a farewell <c>GOAWAY</c> nor a wait to write one.
/// </summary>
/// <param name="connection">The connection written to until then.</param>
/// <param name="abandonment">Cancelled when an answer on the connection is given up on.</param>
internal sealed class NoWritesOnceAbandonedConnection(IConnection connection, CancellationToken abandonment) : IConnection
{
    /// <inheritdoc />
    public EndPoint LocalEndPoint => connection.LocalEndPoint;

    /// <inheritdoc />
    public EndPoint RemoteEndPoint => connection.RemoteEndPoint;

    /// <inheritdoc />
    public TlsSession? TlsSession => connection.TlsSession;

    /// <inheritdoc />
    public ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken) =>
        connection.ReadAsync(buffer, cancellationToken);

    /// <inheritdoc />
    /// <exception cref="OperationCanceledException">The connection was abandoned.</exception>
    public ValueTask WriteAsync(ReadOnlyMemory<byte> bytes, CancellationToken cancellationToken)
    {
        abandonment.ThrowIfCancellationRequested();

        return connection.WriteAsync(bytes, cancellationToken);
    }

    /// <inheritdoc />
    /// <exception cref="OperationCanceledException">The connection was abandoned.</exception>
    public ValueTask CompleteWritesAsync(CancellationToken cancellationToken)
    {
        abandonment.ThrowIfCancellationRequested();

        return connection.CompleteWritesAsync(cancellationToken);
    }

    /// <inheritdoc />
    public void Abort() => connection.Abort();

    /// <inheritdoc />
    public ValueTask<TlsSession> UpgradeToTlsAsync(CancellationToken cancellationToken) =>
        connection.UpgradeToTlsAsync(cancellationToken);

    /// <inheritdoc />
    public ValueTask DisposeAsync() => connection.DisposeAsync();
}
