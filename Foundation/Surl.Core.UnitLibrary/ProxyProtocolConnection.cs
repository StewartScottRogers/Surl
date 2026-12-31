using System.Net;
using Surl.Protocol.Abstractions;

namespace Surl.Core;

/// <summary>
/// Wraps a connection that begins with a PROXY protocol header (ADR-0239): once <see cref="Header"/> is
/// set, <see cref="RemoteEndPoint"/> is the client the header claims, when it claims one. Every other
/// member is the wrapped connection's.
/// </summary>
/// <param name="connection">The connection to wrap.</param>
internal sealed class ProxyProtocolConnection(IConnection connection) : IConnection
{
    /// <summary>The header read from the connection, or <see langword="null"/> before one was.</summary>
    public ProxyProtocolHeader? Header { get; set; }

    /// <summary>Whether any read through this wrapper has returned a byte.</summary>
    public bool HasReceivedBytes { get; private set; }

    /// <summary>The real peer, whatever the header claims.</summary>
    public EndPoint TransportRemoteEndPoint => connection.RemoteEndPoint;

    /// <summary>The real peer when the header claimed another client in its place; otherwise <see langword="null"/>.</summary>
    public EndPoint? ReplacedRemoteEndPoint => Header?.Source is null ? null : connection.RemoteEndPoint;

    /// <inheritdoc/>
    public EndPoint LocalEndPoint => connection.LocalEndPoint;

    /// <inheritdoc/>
    public EndPoint RemoteEndPoint => (EndPoint?)Header?.Source ?? connection.RemoteEndPoint;

    /// <inheritdoc/>
    public TlsSession? TlsSession => connection.TlsSession;

    /// <summary>
    /// The exchange log's note naming the header, the real peer and the claimed client. The claimed address is
    /// written from its parsed value, never from the peer's text.
    /// </summary>
    /// <returns>The note.</returns>
    public string DescribeHeader()
    {
        var claim = Header!.Source is { } source ? $"client {source}" : "no client address claimed";

        return $"PROXY protocol v{Header.Version} header from {connection.RemoteEndPoint}: {claim}.";
    }

    /// <inheritdoc/>
    public async ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken)
    {
        var count = await connection.ReadAsync(buffer, cancellationToken);
        HasReceivedBytes |= count > 0;

        return count;
    }

    /// <inheritdoc/>
    public ValueTask<byte?> PeekByteAsync(TimeSpan wait, CancellationToken cancellationToken) =>
        connection.PeekByteAsync(wait, cancellationToken);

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
    public void UseTlsLoginJudge(ITlsLoginJudge judge) => connection.UseTlsLoginJudge(judge);

    /// <inheritdoc/>
    public void EndLingeringCloseWhenCancelled(CancellationToken cancellationToken) =>
        connection.EndLingeringCloseWhenCancelled(cancellationToken);

    /// <inheritdoc/>
    public ValueTask DisposeAsync() => connection.DisposeAsync();
}
