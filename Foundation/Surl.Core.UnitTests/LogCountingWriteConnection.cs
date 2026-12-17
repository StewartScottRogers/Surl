using System.Net;
using Surl.Protocol.Abstractions;

namespace Surl.Core;

/// <summary>
/// A connection whose write notes how many entries the exchange log held at the moment the bytes reached the
/// transport, which is the moment a peer could read them.
/// </summary>
internal sealed class LogCountingWriteConnection(RecordingExchangeLog log) : IConnection
{
    public int EntriesLoggedWhenTheWriteReachedTheTransport { get; private set; } = -1;

    public EndPoint LocalEndPoint => new IPEndPoint(IPAddress.Loopback, 1);

    public EndPoint RemoteEndPoint => new IPEndPoint(IPAddress.Loopback, 2);

    public TlsSession? TlsSession => null;

    public ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken) => ValueTask.FromResult(0);

    public ValueTask WriteAsync(ReadOnlyMemory<byte> bytes, CancellationToken cancellationToken)
    {
        EntriesLoggedWhenTheWriteReachedTheTransport = log.Entries.Count;

        return ValueTask.CompletedTask;
    }

    public ValueTask CompleteWritesAsync(CancellationToken cancellationToken) => ValueTask.CompletedTask;

    public void Abort()
    {
    }

    public ValueTask<TlsSession> UpgradeToTlsAsync(CancellationToken cancellationToken) => throw new NotSupportedException();

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;
}
