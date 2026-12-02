using System.Net;
using Surl.Protocol.Abstractions;

namespace Surl.HttpServing;

/// <summary>
/// A hand-written <see cref="IConnection"/> that reads its request from an
/// <see cref="InMemoryConnection"/>, completes its first <paramref name="writesThatComplete"/>
/// writes, and never completes a later write or the completion of its writes: each waits until
/// its token is cancelled, as to a client that stopped reading. With
/// <paramref name="ignoresCancellation"/>, a stalled call outlasts its token too.
/// </summary>
internal sealed class StalledWriteConnection(byte[] request, int writesThatComplete, bool ignoresCancellation = false) : IConnection
{
    private readonly InMemoryConnection inner = new([request]);
    private readonly TaskCompletionSource<CancellationToken> stalled = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private int writeCount;

    public EndPoint LocalEndPoint => inner.LocalEndPoint;

    public EndPoint RemoteEndPoint => inner.RemoteEndPoint;

    public TlsSession? TlsSession => null;

    public bool Aborted { get; private set; }

    /// <summary>
    /// Completes, with the token the stalled call was given, once a call stalls.
    /// </summary>
    public Task<CancellationToken> Stalled => stalled.Task;

    public ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken) => inner.ReadAsync(buffer, cancellationToken);

    public ValueTask WriteAsync(ReadOnlyMemory<byte> bytes, CancellationToken cancellationToken) =>
        ++writeCount <= writesThatComplete ? ValueTask.CompletedTask : StallAsync(cancellationToken);

    public ValueTask CompleteWritesAsync(CancellationToken cancellationToken) => StallAsync(cancellationToken);

    public void Abort() => Aborted = true;

    public ValueTask<TlsSession> UpgradeToTlsAsync(CancellationToken cancellationToken) =>
        throw new NotSupportedException("This connection never upgrades.");

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    private async ValueTask StallAsync(CancellationToken cancellationToken)
    {
        stalled.TrySetResult(cancellationToken);
        await Task.Delay(Timeout.InfiniteTimeSpan, ignoresCancellation ? CancellationToken.None : cancellationToken);
    }
}
