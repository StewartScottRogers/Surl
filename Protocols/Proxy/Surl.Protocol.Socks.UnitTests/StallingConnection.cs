using System.Net;
using Surl.Protocol.Abstractions;

namespace Surl.Protocol.Socks;

/// <summary>
/// An <see cref="IConnection"/> over an <see cref="InMemoryConnection"/> whose client stops
/// reading: a write, or with <c>stallsOnlyCompletion</c> the completion of writes, never completes
/// until its token is cancelled.
/// </summary>
internal sealed class StallingConnection(InMemoryConnection inner, bool stallsOnlyCompletion = false) : IConnection
{
    private readonly TaskCompletionSource stalled = new(TaskCreationOptions.RunContinuationsAsynchronously);

    /// <summary>Completes once the server is waiting on the call that never completes.</summary>
    public Task Stalled => stalled.Task;

    public EndPoint LocalEndPoint => inner.LocalEndPoint;

    public EndPoint RemoteEndPoint => inner.RemoteEndPoint;

    public TlsSession? TlsSession => inner.TlsSession;

    public ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken) =>
        inner.ReadAsync(buffer, cancellationToken);

    public ValueTask WriteAsync(ReadOnlyMemory<byte> bytes, CancellationToken cancellationToken) =>
        stallsOnlyCompletion ? inner.WriteAsync(bytes, cancellationToken) : StallAsync(cancellationToken);

    public ValueTask CompleteWritesAsync(CancellationToken cancellationToken) => StallAsync(cancellationToken);

    public void Abort() => inner.Abort();

    public ValueTask<TlsSession> UpgradeToTlsAsync(CancellationToken cancellationToken) => inner.UpgradeToTlsAsync(cancellationToken);

    public ValueTask DisposeAsync() => inner.DisposeAsync();

    private async ValueTask StallAsync(CancellationToken cancellationToken)
    {
        stalled.TrySetResult();
        await Task.Delay(Timeout.InfiniteTimeSpan, cancellationToken);
    }
}
