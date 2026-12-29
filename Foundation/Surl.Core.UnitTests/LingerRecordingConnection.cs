using System.Net;
using Surl.Protocol.Abstractions;

namespace Surl.Core;

/// <summary>
/// An in-memory connection that keeps the token the engine gives it to end a lingering close, and can
/// stand for a client that never half-closes: its dispose then completes only when that token is cancelled.
/// </summary>
internal sealed class LingerRecordingConnection(bool clientNeverHalfCloses = false) : IConnection
{
    private readonly InMemoryConnection inner = new([]);
    private readonly TaskCompletionSource disposing = new(TaskCreationOptions.RunContinuationsAsynchronously);

    public CancellationToken LingeringCloseEnd { get; private set; }

    public Task WhenDisposing => disposing.Task;

    public EndPoint LocalEndPoint => inner.LocalEndPoint;

    public EndPoint RemoteEndPoint => inner.RemoteEndPoint;

    public TlsSession? TlsSession => inner.TlsSession;

    public ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken) => inner.ReadAsync(buffer, cancellationToken);

    public ValueTask WriteAsync(ReadOnlyMemory<byte> bytes, CancellationToken cancellationToken) => inner.WriteAsync(bytes, cancellationToken);

    public ValueTask CompleteWritesAsync(CancellationToken cancellationToken) => inner.CompleteWritesAsync(cancellationToken);

    public void Abort() => inner.Abort();

    public ValueTask<TlsSession> UpgradeToTlsAsync(CancellationToken cancellationToken) => inner.UpgradeToTlsAsync(cancellationToken);

    public void EndLingeringCloseWhenCancelled(CancellationToken cancellationToken) => LingeringCloseEnd = cancellationToken;

    public async ValueTask DisposeAsync()
    {
        disposing.TrySetResult();
        if (clientNeverHalfCloses)
        {
            await Task.Delay(Timeout.InfiniteTimeSpan, LingeringCloseEnd).ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);
        }

        await inner.DisposeAsync();
    }
}
