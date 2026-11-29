using System.Net;
using Surl.Protocol.Abstractions;

namespace Surl.Extended.Protocol.Amqp0.UnitTests;

/// <summary>
/// A connection over an <see cref="InMemoryConnection"/> whose write of a heartbeat frame throws
/// <see cref="IOException"/> - a client dropped while the broker had nothing else to write.
/// </summary>
internal sealed class UnitTestHeartbeatFailingConnection(InMemoryConnection inner) : IConnection
{
    public const string FailureMessage = "the heartbeat could not be written";

    private volatile bool heartbeatFailed;

    public bool HeartbeatFailed => heartbeatFailed;

    public EndPoint LocalEndPoint => inner.LocalEndPoint;

    public EndPoint RemoteEndPoint => inner.RemoteEndPoint;

    public TlsSession? TlsSession => inner.TlsSession;

    public ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken) => inner.ReadAsync(buffer, cancellationToken);

    public ValueTask WriteAsync(ReadOnlyMemory<byte> bytes, CancellationToken cancellationToken)
    {
        if (!bytes.Span.SequenceEqual(Amqp0TestBytes.Heartbeat))
        {
            return inner.WriteAsync(bytes, cancellationToken);
        }

        heartbeatFailed = true;
        return ValueTask.FromException(new IOException(FailureMessage));
    }

    public ValueTask CompleteWritesAsync(CancellationToken cancellationToken) => inner.CompleteWritesAsync(cancellationToken);

    public void Abort() => inner.Abort();

    public ValueTask<TlsSession> UpgradeToTlsAsync(CancellationToken cancellationToken) => inner.UpgradeToTlsAsync(cancellationToken);

    public ValueTask DisposeAsync() => inner.DisposeAsync();
}
