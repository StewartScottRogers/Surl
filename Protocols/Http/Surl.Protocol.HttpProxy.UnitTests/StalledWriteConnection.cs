using System.Net;
using Surl.Protocol.Abstractions;

namespace Surl.Protocol.HttpProxy;

/// <summary>
/// A hand-written <see cref="IConnection"/> to a client that stops reading: it reads
/// <paramref name="chunks"/> and stays open, completes its first
/// <paramref name="writesThatComplete"/> writes, and never completes a later write or the
/// completion of its writes. A stalled call waits until its token is cancelled, or for ever with
/// <paramref name="ignoresCancellation"/>, as a TLS close_notify, which takes no token, does.
/// </summary>
internal sealed class StalledWriteConnection(
    IEnumerable<ReadOnlyMemory<byte>> chunks,
    int writesThatComplete = 0,
    bool ignoresCancellation = false,
    TlsSession? tlsSession = null) : IConnection
{
    private readonly InMemoryConnection inner = new(chunks, peerHalfClosesWhenExhausted: false, initialTlsSession: tlsSession);
    private readonly TaskCompletionSource stalled = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private int writeCalls;

    public EndPoint LocalEndPoint => inner.LocalEndPoint;

    public EndPoint RemoteEndPoint => inner.RemoteEndPoint;

    public TlsSession? TlsSession => inner.TlsSession;

    public bool Aborted => inner.Aborted;

    /// <summary>Completes once a call stalls.</summary>
    public Task Stalled => stalled.Task;

    /// <summary>How often a write was asked for.</summary>
    public int WriteCalls => Volatile.Read(ref writeCalls);

    /// <summary>The bytes of the writes that completed.</summary>
    public byte[] WrittenBytes => inner.WrittenBytes;

    public ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken) => inner.ReadAsync(buffer, cancellationToken);

    public ValueTask WriteAsync(ReadOnlyMemory<byte> bytes, CancellationToken cancellationToken) =>
        Interlocked.Increment(ref writeCalls) <= writesThatComplete ? inner.WriteAsync(bytes, cancellationToken) : StallAsync(cancellationToken);

    public ValueTask CompleteWritesAsync(CancellationToken cancellationToken) => StallAsync(cancellationToken);

    public void Abort() => inner.Abort();

    public ValueTask<TlsSession> UpgradeToTlsAsync(CancellationToken cancellationToken) => inner.UpgradeToTlsAsync(cancellationToken);

    public ValueTask DisposeAsync() => inner.DisposeAsync();

    private async ValueTask StallAsync(CancellationToken cancellationToken)
    {
        stalled.TrySetResult();
        await Task.Delay(Timeout.InfiniteTimeSpan, ignoresCancellation ? CancellationToken.None : cancellationToken);
    }
}
