using System.Text;
using Surl.Composition.Stores;
using Surl.Extended.Protocol.Memcached;

namespace Surl.Api;

/// <summary>
/// A running <see cref="SurlServer"/>'s memcached items, as a test seeds, reads and lists them without speaking
/// memcached (ADR-0234 decision 11): the one cache the <c>memcached</c> and <c>memcacheds</c> listen URLs answer from,
/// apart from the Redis keys. Thread-safe.
/// </summary>
public sealed class SurlServerMemcachedItems
{
    private readonly ComposedStores stores;
    private readonly Action throwIfStopped;

    internal SurlServerMemcachedItems(ComposedStores stores, Action throwIfStopped)
    {
        this.stores = stores;
        this.throwIfStopped = throwIfStopped;
    }

    /// <summary>
    /// Sets an item as <c>set</c> would, its key and value written as UTF-8, replacing the one under the key; the fault
    /// plan is not consulted. Publishes as the bytes overload does.
    /// </summary>
    /// <param name="key">The key, 1 to 250 bytes as UTF-8 with no space, carriage return or line feed.</param>
    /// <param name="value">The value, at most 1048576 bytes as UTF-8.</param>
    /// <param name="expiry">How long the item lives, or <see langword="null"/> for no expiry.</param>
    /// <param name="flags">The number a client reads with the value.</param>
    /// <param name="cancellationToken">Cancels the seed before it starts.</param>
    /// <returns>A task that completes once the item is written.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="key"/> or <paramref name="value"/> is null.</exception>
    /// <exception cref="ArgumentException">The key or value is not one the cache takes.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="expiry"/> is outside 1 millisecond to 365 days.</exception>
    /// <exception cref="SurlStoreOperationRefusedException">The cache is at a bound, or no <c>memcached</c> or
    /// <c>memcacheds</c> listen URL is served.</exception>
    /// <exception cref="ObjectDisposedException">The server was stopped.</exception>
    public Task SetAsync(string key, string value, TimeSpan? expiry = null, uint flags = 0, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(key);
        ArgumentNullException.ThrowIfNull(value);
        return SetAsync(Encoding.UTF8.GetBytes(key), Encoding.UTF8.GetBytes(value), expiry, flags, cancellationToken);
    }

    /// <summary>
    /// Sets an item from raw bytes as <c>set</c> would, replacing the one under the key; the fault plan is not
    /// consulted. Publishes a <see cref="Protocol.Abstractions.StoreChangedEvent"/> with
    /// <see cref="Protocol.Abstractions.StoreChange.Seeded"/> for the store <c>memcached</c>. A reset drops what is set
    /// here, and sets an item <see cref="SurlServerOptions.MemcachedItems"/> gave back to its start-time value.
    /// </summary>
    /// <param name="key">The key, 1 to 250 bytes with no space, carriage return or line feed.</param>
    /// <param name="value">The value, at most 1048576 bytes, whatever <c>--max-filesize</c> says.</param>
    /// <param name="expiry">How long the item lives, or <see langword="null"/> for no expiry.</param>
    /// <param name="flags">The number a client reads with the value.</param>
    /// <param name="cancellationToken">Cancels the seed before it starts.</param>
    /// <returns>A task that completes once the item is written.</returns>
    /// <exception cref="ArgumentException">The key or value is not one the cache takes.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="expiry"/> is outside 1 millisecond to 365 days.</exception>
    /// <exception cref="SurlStoreOperationRefusedException">The cache is at a bound, or no <c>memcached</c> or
    /// <c>memcacheds</c> listen URL is served.</exception>
    /// <exception cref="ObjectDisposedException">The server was stopped.</exception>
    public Task SetAsync(ReadOnlyMemory<byte> key, ReadOnlyMemory<byte> value, TimeSpan? expiry = null, uint flags = 0, CancellationToken cancellationToken = default)
    {
        throwIfStopped();
        cancellationToken.ThrowIfCancellationRequested();
        Seed(stores, key, value, flags, expiry, keepOnReset: false);
        return Task.CompletedTask;
    }

    /// <summary>Reads one live item back, its key written as UTF-8, as the bytes overload does.</summary>
    /// <param name="key">The key.</param>
    /// <param name="cancellationToken">Cancels the read.</param>
    /// <returns>The item.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="key"/> is null.</exception>
    /// <exception cref="SurlNotFoundException">The key is absent or expired, or no <c>memcached</c> or
    /// <c>memcacheds</c> listen URL is served.</exception>
    /// <exception cref="ObjectDisposedException">The server was stopped.</exception>
    public Task<SurlMemcachedItem> GetAsync(string key, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(key);
        return GetAsync(Encoding.UTF8.GetBytes(key), cancellationToken);
    }

    /// <summary>Reads one live item back from raw key bytes. Publishes nothing, asks no fault rule and removes nothing.</summary>
    /// <param name="key">The key's bytes.</param>
    /// <param name="cancellationToken">Cancels the read.</param>
    /// <returns>The item.</returns>
    /// <exception cref="SurlNotFoundException">The key is absent or expired, or no <c>memcached</c> or
    /// <c>memcacheds</c> listen URL is served.</exception>
    /// <exception cref="ObjectDisposedException">The server was stopped.</exception>
    public Task<SurlMemcachedItem> GetAsync(ReadOnlyMemory<byte> key, CancellationToken cancellationToken = default)
    {
        throwIfStopped();
        cancellationToken.ThrowIfCancellationRequested();
        return SurlReadResults.Completed(() =>
        {
            var item = SurlReadResults.ValueOrThrow(stores.ReadMemcachedItem(key));
            return new SurlMemcachedItem(new(item.Key, item.Flags, item.Cas, item.Value.Length, item.ExpiresAt), item.Value);
        });
    }

    /// <summary>
    /// Lists live items whose key matches a glob, read as Redis reads <c>KEYS</c>, in ordinal order of the key bytes,
    /// one page at a time and without their values. Publishes nothing and asks no fault rule.
    /// </summary>
    /// <param name="pattern">The glob, matched on bytes as its UTF-8 bytes; <c>*</c> lists every item.</param>
    /// <param name="afterKey">The last key seen, or <see langword="null"/> to start at the first.</param>
    /// <param name="limit">The most items to return, 1 to 1000.</param>
    /// <param name="cancellationToken">Cancels the listing.</param>
    /// <returns>The page; empty when no <c>memcached</c> or <c>memcacheds</c> listen URL is served.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="pattern"/> is null.</exception>
    /// <exception cref="SurlReadRefusedException">The limit is outside 1 to 1000.</exception>
    /// <exception cref="ObjectDisposedException">The server was stopped.</exception>
    public Task<SurlMemcachedItemPage> ListAsync(string pattern, string? afterKey = null, int limit = 100, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(pattern);
        throwIfStopped();
        cancellationToken.ThrowIfCancellationRequested();
        return SurlReadResults.Completed(() =>
        {
            var after = afterKey is null ? default : Encoding.UTF8.GetBytes(afterKey);
            var page = SurlReadResults.ValueOrThrow(stores.ListMemcachedItems(pattern, after, limit));
            return new SurlMemcachedItemPage([.. page.Items.Select(InfoOf)], page.HasMore);
        });
    }

    /// <summary>Seeds one item into <paramref name="stores"/> and turns the cache's refusal into the exception a test sees.</summary>
    /// <exception cref="SurlStoreOperationRefusedException">The cache refused the item, or no cache is held.</exception>
    internal static void Seed(ComposedStores stores, ReadOnlyMemory<byte> key, ReadOnlyMemory<byte> value, uint flags, TimeSpan? expiry, bool keepOnReset)
    {
        try
        {
            stores.SeedMemcachedItem(key, value, flags, expiry, keepOnReset);
        }
        catch (InvalidOperationException refused)
        {
            throw new SurlStoreOperationRefusedException(MemcachedItems.StoreName, "set_item", refused.Message);
        }
    }

    private static SurlMemcachedItemInfo InfoOf(MemcachedItemInfo info) =>
        new(info.Key, info.Flags, info.Cas, info.ByteCount, info.ExpiresAt);
}
