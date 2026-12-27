using Surl.Extended.Protocol.Memcached;
using Surl.Protocol.Abstractions;

namespace Surl.Composition.Stores;

public sealed partial class ComposedStores
{
    /// <summary>
    /// Reads one live memcached item back, as <see cref="MemcachedItems.ReadItem"/> does. Publishes nothing, asks no
    /// fault rule and removes nothing (ADR-0234 decision 11).
    /// </summary>
    /// <param name="key">The key's bytes.</param>
    /// <returns><see cref="ComposedReadOutcome.Found"/> with a copy of the item;
    /// <see cref="ComposedReadOutcome.NotFound"/> for an absent or expired key, or when no <c>memcached</c> or
    /// <c>memcacheds</c> listen URL is served.</returns>
    public ComposedReadResult<MemcachedItem> ReadMemcachedItem(ReadOnlyMemory<byte> key) =>
        MemcachedItemsStoreRegistration.Read(HeldMemcachedItems, key);

    /// <summary>
    /// Lists live memcached items whose key matches a glob, in ordinal order of the key bytes, one page at a time,
    /// without their values. Publishes nothing and asks no fault rule (ADR-0234 decision 11).
    /// </summary>
    /// <param name="pattern">The glob; <c>*</c> lists every item.</param>
    /// <param name="after">The last key seen; empty starts at the first.</param>
    /// <param name="limit">The most items to return, 1 to 1000 (default 100).</param>
    /// <returns>The page; <see cref="ComposedReadOutcome.Refused"/> for a limit outside 1 to 1000; an empty page
    /// when no <c>memcached</c> or <c>memcacheds</c> listen URL is served.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="pattern"/> is <see langword="null"/>.</exception>
    public ComposedReadResult<MemcachedItemPage> ListMemcachedItems(string pattern, ReadOnlyMemory<byte> after = default, int limit = 100) =>
        MemcachedItemsStoreRegistration.List(HeldMemcachedItems, pattern, after, limit);

    /// <summary>
    /// Writes one memcached item as <see cref="MemcachedItems.SeedItem"/> does: never consults the fault plan;
    /// publishes <see cref="StoreChange.Seeded"/> (ADR-0234 decision 11).
    /// </summary>
    /// <param name="key">The key, 1 to 250 bytes with no space, carriage return or line feed.</param>
    /// <param name="value">The value, at most <see cref="MemcachedItems.LargestValueByteCount"/> bytes.</param>
    /// <param name="flags">The number a client reads with the value.</param>
    /// <param name="expiry">How long the item lives, or <see langword="null"/> for one that never expires.</param>
    /// <param name="keepOnReset">Whether a reset writes the item back, its expiry measured again.</param>
    /// <exception cref="ArgumentException">The key, value or expiry is not one the cache takes.</exception>
    /// <exception cref="InvalidOperationException">The cache is at a bound, or no <c>memcached</c> or
    /// <c>memcacheds</c> listen URL is served.</exception>
    public void SeedMemcachedItem(ReadOnlyMemory<byte> key, ReadOnlyMemory<byte> value, uint flags, TimeSpan? expiry, bool keepOnReset) =>
        MemcachedItemsStoreRegistration.Seed(HeldMemcachedItems, key, value, flags, expiry, keepOnReset);

    private MemcachedItems? HeldMemcachedItems => registry.FindHeld<MemcachedItems>();
}
