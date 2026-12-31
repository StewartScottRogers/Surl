using Surl.Protocol.Abstractions;

namespace Surl.Extended.Protocol.Masque;

/// <summary>
/// Watches an upgraded connection for the client leaving while a fault rule holds a datagram and no capsule read is waiting on
/// the connection, and cancels <see cref="ClientLeft"/> when the client closes or resets it. A waiting capsule read notices a
/// departure itself and nothing else may read beside it, so <see cref="ReadAsync"/> ends the watch before it reads, and the
/// watch starts again when the read returns while a hold is still in place.
/// </summary>
/// <param name="connection">The upgraded connection.</param>
/// <param name="log">Where a departure is noted.</param>
internal sealed class MasqueClientDepartureWatch(IConnection connection, IExchangeLog log)
{
    // The most a watch reads ahead of the capsules, as for a command's hold (ADR-0141, amendment 2, decision 2).
    private const int PeerWatchBufferBytes = 64 * 1024;

    private readonly Lock gate = new();
    private readonly CancellationTokenSource clientLeft = new();
    private int holdCount;
    private bool isReading;
    private CancellationTokenSource? watchStop;

    // The last watch started. It ends once its stop is cancelled, and no watch or read touches the connection before it has.
    private Task watching = Task.CompletedTask;

    /// <summary>Cancelled when a watch sees the client gone.</summary>
    public CancellationToken ClientLeft => clientLeft.Token;

    /// <summary>Records a hold that has started: the connection is watched whenever no capsule read is waiting on it.</summary>
    /// <returns>Disposed when the hold has ended; the watch is stopped if it was the last hold.</returns>
    public IDisposable Hold()
    {
        Change(holdsAdded: 1);
        return new EndOfHold(this);
    }

    /// <summary>Runs the one capsule read that may wait on the connection, with no watch beside it.</summary>
    /// <param name="read">The read.</param>
    /// <returns>What the read returned.</returns>
    public async Task<T> ReadAsync<T>(Func<Task<T>> read)
    {
        Change(holdsAdded: 0, nowReading: true);
        await watching;
        try
        {
            return await read();
        }
        finally
        {
            Change(holdsAdded: 0, nowReading: false);
        }
    }

    // Starts or stops the watch to match the holds and the read.
    private void Change(int holdsAdded, bool? nowReading = null)
    {
        lock (gate)
        {
            holdCount += holdsAdded;
            isReading = nowReading ?? isReading;
            if (holdCount == 0 || isReading)
            {
                watchStop?.Cancel();
                watchStop = null;
            }
            else if (watchStop is null)
            {
                watchStop = new CancellationTokenSource();
                watching = CancelWhenClientLeavesAsync(watching, watchStop.Token);
            }
        }
    }

    private async Task CancelWhenClientLeavesAsync(Task previousWatch, CancellationToken cancellationToken)
    {
        await previousWatch;
        try
        {
            var outcome = await connection.WatchForPeerCloseAsync(PeerWatchBufferBytes, cancellationToken);
            if (outcome is not (PeerWatchOutcome.PeerClosed or PeerWatchOutcome.PeerReset))
            {
                return;
            }
        }
        catch (OperationCanceledException)
        {
            return;
        }
        catch (IOException)
        {
            // The connection was reset.
        }

        log.Note("The client left the connection during a fault rule's hold.");
        await clientLeft.CancelAsync();
    }

    private sealed class EndOfHold(MasqueClientDepartureWatch watch) : IDisposable
    {
        public void Dispose() => watch.Change(holdsAdded: -1);
    }
}
