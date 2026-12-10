using System.Threading.Channels;
using Surl.Protocol.Abstractions;

namespace Surl.Core;

/// <summary>
/// One subscriber's view of a <see cref="SurlEventStream"/>: the events published after it was
/// made, in stream order, held in a bounded buffer that drops the oldest undelivered event when
/// full, so a slow reader loses events and never slows a server (ADR-0124, decision 1).
/// </summary>
/// <remarks>
/// A filter that throws refuses the event, and the first such failure is delivered to this subscription alone
/// as one <see cref="HookFailedEvent"/> whose hook ID is <see cref="FilterHookId"/> (later failures stay silent).
/// Disposing it stops delivery: nothing published afterwards reaches it, and
/// <see cref="ReadAllAsync"/> ends once the events already buffered have been read.
/// </remarks>
public sealed class SurlEventSubscription : IAsyncDisposable
{
    /// <summary>The <see cref="HookFailedEvent.HookId"/> of a subscription's throwing filter.</summary>
    public const string FilterHookId = "subscription-filter";

    private readonly Channel<SurlEvent> events;
    private readonly Action<SurlEventSubscription> unsubscribe;
    private readonly Func<SurlEvent, bool>? filter;
    private long droppedEventCount;
    private bool isFilterFailureReported;

    internal SurlEventSubscription(SurlEventSubscriptionOptions options, Action<SurlEventSubscription> unsubscribe)
    {
        events = Channel.CreateBounded<SurlEvent>(
            new BoundedChannelOptions(options.Capacity)
            {
                FullMode = BoundedChannelFullMode.DropOldest,
                SingleWriter = true,
            },
            _ => Interlocked.Increment(ref droppedEventCount));
        IncludesBytes = options.IncludeBytes;
        filter = options.Filter;
        this.unsubscribe = unsubscribe;
    }

    /// <summary>
    /// How many events this subscription dropped because its buffer was full; the gap also shows
    /// in <see cref="SurlEvent.Sequence"/>.
    /// </summary>
    public long DroppedEventCount => Interlocked.Read(ref droppedEventCount);

    /// <summary>
    /// Whether this subscription receives <see cref="ExchangeBytesEvent"/>s.
    /// </summary>
    public bool IncludesBytes { get; }

    /// <summary>
    /// Reads the events as they arrive, in stream order, until the subscription is disposed and
    /// its buffer drained, or <paramref name="cancellationToken"/> is cancelled.
    /// </summary>
    /// <param name="cancellationToken">Stops the wait for the next event.</param>
    /// <returns>The events.</returns>
    public IAsyncEnumerable<SurlEvent> ReadAllAsync(CancellationToken cancellationToken) =>
        events.Reader.ReadAllAsync(cancellationToken);

    /// <summary>
    /// Takes the next buffered event without waiting.
    /// </summary>
    /// <param name="surlEvent">The event, when one was buffered.</param>
    /// <returns><see langword="true"/> when an event was taken.</returns>
    public bool TryRead(out SurlEvent? surlEvent) => events.Reader.TryRead(out surlEvent);

    /// <summary>
    /// Stops delivery to this subscription.
    /// </summary>
    /// <returns>A completed task.</returns>
    public ValueTask DisposeAsync()
    {
        unsubscribe(this);
        events.Writer.TryComplete();

        return ValueTask.CompletedTask;
    }

    // Called under the stream's lock. Never blocks: a full buffer drops its oldest event.
    internal void Offer(SurlEvent surlEvent)
    {
        if ((surlEvent is not ExchangeBytesEvent || IncludesBytes) && Accepts(surlEvent))
        {
            events.Writer.TryWrite(surlEvent);
        }
    }

    // A filter that throws refuses the event rather than throwing into the publisher. The first failure is
    // reported once, into this subscription's own buffer, as a HookFailedEvent stamped like the event it refused.
    private bool Accepts(SurlEvent surlEvent)
    {
        try
        {
            return filter?.Invoke(surlEvent) ?? true;
        }
        catch (Exception exception)
        {
            ReportFilterFailureOnce(surlEvent, exception);

            return false;
        }
    }

    private void ReportFilterFailureOnce(SurlEvent refused, Exception exception)
    {
        if (!isFilterFailureReported)
        {
            isFilterFailureReported = true;
            events.Writer.TryWrite(new HookFailedEvent(FilterHookId, HookFailure.Threw, exception.Message)
            {
                Sequence = refused.Sequence,
                At = refused.At,
            });
        }
    }
}
