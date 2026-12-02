using System.Net;
using Surl.Protocol.Abstractions;

namespace Surl.Extended.Protocol.Kafka.UnitTests;

/// <summary>
/// A hand-written <see cref="IConnection"/> whose client sends its requests, stays connected and
/// reads nothing: every write waits until its token is cancelled, as on a peer whose receive window is full.
/// </summary>
internal sealed class UnitTestStalledWriteConnection(params byte[][] requests) : IConnection
{
    private readonly InMemoryConnection inner = new(requests.Select(request => (ReadOnlyMemory<byte>)request), peerHalfClosesWhenExhausted: false);
    private readonly TaskCompletionSource<CancellationToken> stalled = new(TaskCreationOptions.RunContinuationsAsynchronously);

    public EndPoint LocalEndPoint => inner.LocalEndPoint;

    public EndPoint RemoteEndPoint => inner.RemoteEndPoint;

    public TlsSession? TlsSession => null;

    /// <summary>Completes, with the token the first write was given, once a write stalls.</summary>
    public Task<CancellationToken> Stalled => stalled.Task;

    public bool Aborted { get; private set; }

    public ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken) => inner.ReadAsync(buffer, cancellationToken);

    public async ValueTask WriteAsync(ReadOnlyMemory<byte> bytes, CancellationToken cancellationToken)
    {
        stalled.TrySetResult(cancellationToken);
        await Task.Delay(Timeout.InfiniteTimeSpan, cancellationToken);
    }

    public ValueTask CompleteWritesAsync(CancellationToken cancellationToken) => ValueTask.CompletedTask;

    public void Abort() => Aborted = true;

    public ValueTask<TlsSession> UpgradeToTlsAsync(CancellationToken cancellationToken) =>
        throw new NotSupportedException("This connection never upgrades.");

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;
}
