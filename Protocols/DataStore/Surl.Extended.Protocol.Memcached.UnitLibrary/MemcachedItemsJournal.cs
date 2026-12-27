using System.Collections.Concurrent;
using Surl.Protocol.Abstractions;

namespace Surl.Extended.Protocol.Memcached;

/// <summary>
/// The changes made to a <see cref="MemcachedItems"/> cache, waiting to be published (ADR-0234 decision 8).
/// A change is noted while the item lock is held, which fixes its place in the order, and published after
/// the lock is released, so no subscriber is ever called with it held.
/// </summary>
internal sealed class MemcachedItemsJournal(ISurlEventPublisher events)
{
    private readonly ConcurrentQueue<StoreChangedEvent> pending = new();

    // One thread publishes at a time, so the changes leave in the order they were noted.
    private readonly Lock publishing = new();

    /// <summary>Notes one change. Called with the item lock held.</summary>
    public void Note(StoreChange change, string name, long? byteCount, long? exchangeId) =>
        pending.Enqueue(new StoreChangedEvent(MemcachedItems.StoreName, change, name, byteCount, exchangeId));

    /// <summary>
    /// Publishes what is noted when the value returned is disposed. An operation declares it before it takes
    /// the item lock, so it is disposed after the lock is released.
    /// </summary>
    public PublicationOnDispose PublishOnDispose() => new(this);

    private void PublishPending()
    {
        lock (publishing)
        {
            while (pending.TryDequeue(out var change))
            {
                events.Publish(change);
            }
        }
    }

    /// <summary>Publishes the noted changes when disposed.</summary>
    internal readonly ref struct PublicationOnDispose(MemcachedItemsJournal journal)
    {
        public void Dispose() => journal.PublishPending();
    }
}
