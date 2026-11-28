using System.Threading.Channels;
using Surl.Protocol.Abstractions;

namespace Surl.Extended.Protocol.Nats;

/// <summary>
/// Everything the server writes to one connection, in order, through one writer (ADR-0113
/// decision 7, "a slow consumer"): a bus delivery is queued here without blocking, and the bytes
/// queued and not yet taken by the transport are counted. One entry at a time may take them past
/// the bound without being counted, so a client that is reading receives a delivery larger than the
/// bound (ADR-0113 amendment 1). While that entry waits, the next one past the bound overflows the
/// outbox: it takes nothing more, and the write in progress is cancelled.
/// </summary>
/// <param name="maxPendingBytes">The most bytes queued and not yet written, the one uncounted entry aside.</param>
internal sealed class NatsOutbox(long maxPendingBytes) : IDisposable
{
    private readonly Channel<Entry> queued = Channel.CreateUnbounded<Entry>(new UnboundedChannelOptions { SingleReader = true });
    private readonly CancellationTokenSource overflow = new();
    private readonly Lock gate = new();
    private long countedBytes;
    private bool isUncountedEntryWaiting;
    private volatile bool hasOverflowed;

    /// <summary>Whether more waited unwritten than the outbox takes, so the connection is a slow consumer.</summary>
    public bool HasOverflowed => hasOverflowed;

    /// <summary>
    /// Queues bytes to be written after everything queued before them; never blocks. Bytes that
    /// would take the counted ones past the bound are queued uncounted when no uncounted entry is
    /// waiting; otherwise they are dropped and the outbox overflows. Once the outbox is complete
    /// they are dropped.
    /// </summary>
    public void Enqueue(byte[] bytes)
    {
        lock (gate)
        {
            var entry = new Entry(bytes, countedBytes + bytes.Length <= maxPendingBytes);
            if (!entry.IsCounted && isUncountedEntryWaiting)
            {
                Overflow();
            }
            else if (queued.Writer.TryWrite(entry))
            {
                countedBytes += entry.CountedLength;
                isUncountedEntryWaiting |= !entry.IsCounted;
            }
        }
    }

    /// <summary>Takes nothing more; the writer ends once it has written what is queued.</summary>
    public void Complete() => queued.Writer.TryComplete();

    /// <summary>
    /// Takes nothing more and writes nothing more: what is queued is discarded and the write in
    /// progress is cancelled, as when the connection is aborted. It is not an overflow.
    /// </summary>
    public void Abandon()
    {
        queued.Writer.TryComplete();
        overflow.Cancel();
    }

    /// <summary>Releases the overflow's cancellation, once the writer has ended.</summary>
    public void Dispose() => overflow.Dispose();

    /// <summary>
    /// Writes everything queued, in order, until the outbox is complete and empty or it overflows.
    /// </summary>
    /// <param name="connection">The connection written to.</param>
    /// <param name="cancellationToken">Ends the writing with an <see cref="OperationCanceledException"/>.</param>
    /// <returns>A task that completes when the writing ends, or fails as the transport's write did.</returns>
    public async Task WriteAllAsync(IConnection connection, CancellationToken cancellationToken)
    {
        using var cancellation = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, overflow.Token);
        try
        {
            await foreach (var entry in queued.Reader.ReadAllAsync(cancellation.Token))
            {
                await connection.WriteAsync(entry.Bytes, cancellation.Token);
                Release(entry);
            }
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            // Only the overflow cancels the linked token without the caller's.
        }
    }

    // Called under the gate. The first time only.
    private void Overflow()
    {
        if (hasOverflowed)
        {
            return;
        }

        hasOverflowed = true;
        queued.Writer.TryComplete();
        // Cancelled off this thread: a bus delivery calls Enqueue and must not run the writer.
        _ = overflow.CancelAsync();
    }

    // The transport has taken the entry: it no longer waits.
    private void Release(Entry entry)
    {
        lock (gate)
        {
            countedBytes -= entry.CountedLength;
            isUncountedEntryWaiting &= entry.IsCounted;
        }
    }

    private readonly record struct Entry(byte[] Bytes, bool IsCounted)
    {
        public int CountedLength => IsCounted ? Bytes.Length : 0;
    }
}
