using Surl.Extended.Protocol.Memcached;

namespace Surl.Composition.Stores;

/// <summary>
/// Joins the composed memcached items to whole-instance reset, snapshot and restore as the <c>memcached</c> store
/// (ADR-0234 decision 11). The items are held in memory only, so the store is never loaded or saved.
/// </summary>
public static class MemcachedItemsStoreRegistration
{
    /// <summary>
    /// Builds the store that resets, snapshots and restores <paramref name="items"/>; the items publish one
    /// <see cref="Protocol.Abstractions.StoreChange.Reset"/> or
    /// <see cref="Protocol.Abstractions.StoreChange.Restored"/> per run themselves.
    /// </summary>
    /// <param name="items">The items the composed <c>memcached</c> and <c>memcacheds</c> server holds.</param>
    /// <returns>The store.</returns>
    public static DelegateStoreAdapter For(MemcachedItems items)
    {
        ArgumentNullException.ThrowIfNull(items);

        return new DelegateStoreAdapter(
            MemcachedItems.StoreName,
            _ =>
            {
                items.Reset();
                return Task.CompletedTask;
            },
            (maxBytes, _) =>
            {
                var snapshot = items.TakeSnapshot(maxBytes);
                return Task.FromResult(new TakenSnapshot(
                    MemcachedItems.StoreName,
                    snapshot.ByteCount,
                    _ =>
                    {
                        items.Restore(snapshot);
                        return Task.CompletedTask;
                    }));
            })
        {
            Subject = items,
        };
    }
}
