using System.Net;
using Surl.Protocol.Abstractions;

namespace Surl.Extended.Protocol.DnsQuery;

/// <summary>
/// A hand-written <see cref="IConnection"/> to a client that stays connected and stops reading: it
/// reads its request from an <see cref="InMemoryConnection"/>, completes its first
/// <paramref name="writesThatComplete"/> writes, and never completes a later write or the
/// completion of its writes. Each stalled call waits until its token is cancelled.
/// </summary>
internal sealed class DnsStalledWriteConnection(byte[] request, int writesThatComplete) : IConnection
{
    private readonly InMemoryConnection inner = new([request], peerHalfClosesWhenExhausted: false);
    private readonly TaskCompletionSource stalled = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private int writeCount;

    public EndPoint LocalEndPoint => inner.LocalEndPoint;

    public EndPoint RemoteEndPoint => inner.RemoteEndPoint;

    public TlsSession? TlsSession => null;

    public bool Aborted { get; private set; }

    /// <summary>The bytes of the writes that completed.</summary>
    public byte[] WrittenBytes => inner.WrittenBytes;

    /// <summary>Completes once a call stalls.</summary>
    public Task Stalled => stalled.Task;

    public ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken) => inner.ReadAsync(buffer, cancellationToken);

    public ValueTask WriteAsync(ReadOnlyMemory<byte> bytes, CancellationToken cancellationToken) =>
        ++writeCount <= writesThatComplete ? inner.WriteAsync(bytes, cancellationToken) : StallAsync(cancellationToken);

    public ValueTask CompleteWritesAsync(CancellationToken cancellationToken) => StallAsync(cancellationToken);

    public void Abort() => Aborted = true;

    public ValueTask<TlsSession> UpgradeToTlsAsync(CancellationToken cancellationToken) =>
        throw new NotSupportedException("This connection never upgrades.");

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    private async ValueTask StallAsync(CancellationToken cancellationToken)
    {
        stalled.TrySetResult();
        await Task.Delay(Timeout.InfiniteTimeSpan, cancellationToken);
    }
}
