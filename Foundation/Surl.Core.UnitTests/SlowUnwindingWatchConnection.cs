using System.Net;
using Surl.Protocol.Abstractions;

namespace Surl.Core;

/// <summary>
/// A connection whose peer-close watch, once cancelled, finishes only when the test calls
/// <see cref="FinishWatch"/> or <see cref="FinishWatchAsCancelled"/>, as a watch still unwinding on
/// another thread does. Like <c>StreamConnection</c>, it refuses a TLS upgrade or a read while the watch
/// has not finished, and records that it was asked.
/// </summary>
internal sealed class SlowUnwindingWatchConnection : IConnection
{
    private readonly InMemoryConnection inner = new([]);
    private readonly TaskCompletionSource watchStarted = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private readonly TaskCompletionSource watchCancelled = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private readonly TaskCompletionSource<PeerWatchOutcome> watchFinished = new(TaskCreationOptions.RunContinuationsAsynchronously);

    /// <summary>Completes once the watch has been asked for.</summary>
    public Task WatchStarted => watchStarted.Task;

    /// <summary>Completes once the watch's token has been cancelled.</summary>
    public Task WatchCancelled => watchCancelled.Task;

    /// <summary>Whether a read or a TLS upgrade was asked for while the watch had not finished.</summary>
    public bool UsedWhileWatching { get; private set; }

    public bool UpgradeRequested => inner.UpgradeRequested;

    public bool Aborted => inner.Aborted;

    public bool Disposed => inner.Disposed;

    public EndPoint LocalEndPoint => inner.LocalEndPoint;

    public EndPoint RemoteEndPoint => inner.RemoteEndPoint;

    public TlsSession? TlsSession => inner.TlsSession;

    /// <summary>Ends the watch with <paramref name="outcome"/>.</summary>
    public void FinishWatch(PeerWatchOutcome outcome) => watchFinished.SetResult(outcome);

    /// <summary>Ends the watch as a cancelled one ends: with <see cref="OperationCanceledException"/>.</summary>
    public void FinishWatchAsCancelled() => watchFinished.SetCanceled();

    public async ValueTask<PeerWatchOutcome> WatchForPeerCloseAsync(int maxBufferedBytes, CancellationToken cancellationToken)
    {
        using var registration = cancellationToken.Register(() => watchCancelled.TrySetResult());
        watchStarted.TrySetResult();

        return await watchFinished.Task;
    }

    public ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken)
    {
        ThrowIfStillWatching();

        return inner.ReadAsync(buffer, cancellationToken);
    }

    public ValueTask<TlsSession> UpgradeToTlsAsync(CancellationToken cancellationToken)
    {
        ThrowIfStillWatching();

        return inner.UpgradeToTlsAsync(cancellationToken);
    }

    public ValueTask WriteAsync(ReadOnlyMemory<byte> bytes, CancellationToken cancellationToken) =>
        inner.WriteAsync(bytes, cancellationToken);

    public ValueTask CompleteWritesAsync(CancellationToken cancellationToken) => inner.CompleteWritesAsync(cancellationToken);

    public void Abort() => inner.Abort();

    public ValueTask DisposeAsync() => inner.DisposeAsync();

    private void ThrowIfStillWatching()
    {
        if (!watchFinished.Task.IsCompleted)
        {
            UsedWhileWatching = true;

            throw new InvalidOperationException("The watch has not finished.");
        }
    }
}
