using System.Net;
using Surl.Protocol.Abstractions;

namespace Surl.Extended.Protocol.Masque;

/// <summary>
/// A connection whose client stays, and whose watch for it leaving does not end when it is cancelled until the test lets it,
/// as a read being cancelled on a socket takes a moment to let go.
/// </summary>
internal sealed class UnitTestSlowUnwindingWatchConnection : IConnection
{
    private int watchCount;

    /// <summary>Released once for each watch that starts.</summary>
    public SemaphoreSlim WatchStarted { get; } = new(0);

    /// <summary>Releasing this lets one cancelled watch end.</summary>
    public SemaphoreSlim Unwind { get; } = new(0);

    /// <summary>How many watches have started.</summary>
    public int WatchCount => Volatile.Read(ref watchCount);

    public EndPoint LocalEndPoint => new IPEndPoint(IPAddress.Loopback, 18050);

    public EndPoint RemoteEndPoint => new IPEndPoint(IPAddress.Loopback, 50000);

    public TlsSession? TlsSession => null;

    public async ValueTask<PeerWatchOutcome> WatchForPeerCloseAsync(int maxBufferedBytes, CancellationToken cancellationToken)
    {
        Interlocked.Increment(ref watchCount);
        WatchStarted.Release();
        await Task.Delay(Timeout.Infinite, cancellationToken).ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);
        await Unwind.WaitAsync(CancellationToken.None);
        throw new OperationCanceledException(cancellationToken);
    }

    public ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken) => throw new NotSupportedException();

    public ValueTask WriteAsync(ReadOnlyMemory<byte> bytes, CancellationToken cancellationToken) => throw new NotSupportedException();

    public ValueTask CompleteWritesAsync(CancellationToken cancellationToken) => throw new NotSupportedException();

    public ValueTask<TlsSession> UpgradeToTlsAsync(CancellationToken cancellationToken) => throw new NotSupportedException();

    public void Abort()
    {
    }

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;
}
