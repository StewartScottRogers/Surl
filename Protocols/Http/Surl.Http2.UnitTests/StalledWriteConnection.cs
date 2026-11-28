using System.Net;
using Surl.Protocol.Abstractions;

namespace Surl.Http2;

/// <summary>
/// A hand-written <see cref="IConnection"/> that reads its request from an
/// <see cref="InMemoryConnection"/>, completes its first <paramref name="writesThatComplete"/>
/// writes, and never completes a later write or the completion of its writes, as to a client that
/// stopped reading. Each stalled call waits until its token is cancelled; with
/// <paramref name="completionIgnoresItsToken"/> the completion of writes waits for ever, as a TLS
/// <c>close_notify</c>, which takes no token, may. Without
/// <paramref name="peerHalfClosesWhenExhausted"/> the client stays connected after its request.
/// </summary>
internal sealed class StalledWriteConnection(
    byte[] request,
    int writesThatComplete,
    bool completionIgnoresItsToken = false,
    bool peerHalfClosesWhenExhausted = true) : IConnection
{
    private readonly InMemoryConnection inner = new([request], peerHalfClosesWhenExhausted: peerHalfClosesWhenExhausted);
    private readonly TaskCompletionSource<CancellationToken> stalled = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private int writeCount;

    public EndPoint LocalEndPoint => inner.LocalEndPoint;

    public EndPoint RemoteEndPoint => inner.RemoteEndPoint;

    public TlsSession? TlsSession => null;

    public bool Aborted { get; private set; }

    /// <summary>The bytes of the writes that completed.</summary>
    public byte[] WrittenBytes => inner.WrittenBytes;

    /// <summary>Completes, with the token the first stalled call was given, once a call stalls.</summary>
    public Task<CancellationToken> Stalled => stalled.Task;

    public ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken) => inner.ReadAsync(buffer, cancellationToken);

    public ValueTask WriteAsync(ReadOnlyMemory<byte> bytes, CancellationToken cancellationToken) =>
        ++writeCount <= writesThatComplete ? inner.WriteAsync(bytes, cancellationToken) : StallAsync(cancellationToken, cancellationToken);

    public ValueTask CompleteWritesAsync(CancellationToken cancellationToken) =>
        StallAsync(cancellationToken, completionIgnoresItsToken ? CancellationToken.None : cancellationToken);

    public void Abort() => Aborted = true;

    public ValueTask<TlsSession> UpgradeToTlsAsync(CancellationToken cancellationToken) =>
        throw new NotSupportedException("This connection never upgrades.");

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    private async ValueTask StallAsync(CancellationToken given, CancellationToken endsTheStall)
    {
        stalled.TrySetResult(given);
        await Task.Delay(Timeout.InfiniteTimeSpan, endsTheStall);
    }
}
