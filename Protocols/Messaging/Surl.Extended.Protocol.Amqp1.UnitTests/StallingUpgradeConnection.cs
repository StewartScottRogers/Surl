using System.Diagnostics;
using System.Net;
using Surl.Protocol.Abstractions;

namespace Surl.Extended.Protocol.Amqp1.UnitTests;

/// <summary>
/// Wraps an <see cref="InMemoryConnection"/> with a TLS upgrade that never finishes until its token is
/// cancelled: a client that asked for TLS and then sent no handshake.
/// </summary>
internal sealed class StallingUpgradeConnection(InMemoryConnection inner) : IConnection
{
    /// <summary>Whether a TLS upgrade has begun to stall.</summary>
    public bool IsUpgradeStalled { get; private set; }

    public EndPoint LocalEndPoint => inner.LocalEndPoint;

    public EndPoint RemoteEndPoint => inner.RemoteEndPoint;

    public TlsSession? TlsSession => inner.TlsSession;

    public ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken) => inner.ReadAsync(buffer, cancellationToken);

    public ValueTask<byte?> PeekByteAsync(TimeSpan wait, CancellationToken cancellationToken) => inner.PeekByteAsync(wait, cancellationToken);

    public ValueTask WriteAsync(ReadOnlyMemory<byte> bytes, CancellationToken cancellationToken) => inner.WriteAsync(bytes, cancellationToken);

    public ValueTask CompleteWritesAsync(CancellationToken cancellationToken) => inner.CompleteWritesAsync(cancellationToken);

    public void Abort() => inner.Abort();

    public async ValueTask<TlsSession> UpgradeToTlsAsync(CancellationToken cancellationToken)
    {
        IsUpgradeStalled = true;
        await Task.Delay(Timeout.InfiniteTimeSpan, cancellationToken);

        throw new UnreachableException("An infinite delay ends only by being cancelled.");
    }

    public ValueTask DisposeAsync() => inner.DisposeAsync();
}
