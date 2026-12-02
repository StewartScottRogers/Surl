using System.Net;
using Surl.Protocol.Abstractions;

namespace Surl.Protocol.Http;

/// <summary>
/// A connection whose clock moves on just before its second read, so a test decides how long a
/// client took between the first two parts of what it sends. Everything else goes to the
/// connection itself.
/// </summary>
/// <param name="connection">The connection read and written.</param>
/// <param name="clock">The clock moved on.</param>
/// <param name="beforeSecondRead">How far the clock is moved on before the second read.</param>
internal sealed class ClockAdvancingConnection(IConnection connection, ManualTimeProvider clock, TimeSpan beforeSecondRead) : IConnection
{
    private int readCount;

    public EndPoint LocalEndPoint => connection.LocalEndPoint;

    public EndPoint RemoteEndPoint => connection.RemoteEndPoint;

    public TlsSession? TlsSession => connection.TlsSession;

    public ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken)
    {
        if (++readCount == 2)
        {
            clock.Advance(beforeSecondRead);
        }

        return connection.ReadAsync(buffer, cancellationToken);
    }

    public ValueTask WriteAsync(ReadOnlyMemory<byte> bytes, CancellationToken cancellationToken) =>
        connection.WriteAsync(bytes, cancellationToken);

    public ValueTask CompleteWritesAsync(CancellationToken cancellationToken) =>
        connection.CompleteWritesAsync(cancellationToken);

    public void Abort() => connection.Abort();

    public ValueTask<TlsSession> UpgradeToTlsAsync(CancellationToken cancellationToken) =>
        connection.UpgradeToTlsAsync(cancellationToken);

    public ValueTask<byte?> PeekByteAsync(TimeSpan wait, CancellationToken cancellationToken) =>
        connection.PeekByteAsync(wait, cancellationToken);

    public ValueTask<PeerWatchOutcome> WatchForPeerCloseAsync(int maxBufferedBytes, CancellationToken cancellationToken) =>
        connection.WatchForPeerCloseAsync(maxBufferedBytes, cancellationToken);

    public void UseTlsLoginJudge(ITlsLoginJudge judge) => connection.UseTlsLoginJudge(judge);

    public ValueTask DisposeAsync() => connection.DisposeAsync();
}
