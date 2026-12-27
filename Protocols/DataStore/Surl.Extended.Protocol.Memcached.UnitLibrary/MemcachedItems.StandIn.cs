using Surl.Protocol.Abstractions;

namespace Surl.Extended.Protocol.Memcached;

// What a test does with the cache from outside the protocol (ADR-0234 decision 11): seed, read, list,
// reset, snapshot and restore.
public sealed partial class MemcachedItems
{
    /// <summary>The default most bytes <see cref="TakeSnapshot(long)"/> copies: every byte the cache can hold.</summary>
    public const long DefaultMaxSnapshotBytes = MaxByteCount;

    private const int MaxSeedKeyByteCount = 250;

    /// <summary>The longest expiry a seed may give: 365 days.</summary>
    public static readonly TimeSpan MaxSeedExpiry = TimeSpan.FromDays(365);

    private readonly MemcachedKeptSeeds keptSeeds = new();

    /// <summary>
    /// Seeds one item, replacing the one under the key, without consulting the fault plan, and publishes
    /// <see cref="StoreChange.Seeded"/>. A seed is lost by <see cref="Reset"/> unless
    /// <paramref name="keepOnReset"/> is set.
    /// </summary>
    /// <param name="key">The key, 1 to 250 bytes with no space, carriage return or line feed.</param>
    /// <param name="value">The value, at most <see cref="LargestValueByteCount"/> bytes; it is copied.</param>
    /// <param name="flags">The number a client reads with the value.</param>
    /// <param name="expiry">How long the item lives, 1 millisecond to <see cref="MaxSeedExpiry"/>, or
    /// <see langword="null"/> for one that never expires.</param>
    /// <param name="keepOnReset">Whether <see cref="Reset"/> writes the item back, its expiry measured again.</param>
    /// <exception cref="ArgumentException">The key or value is not one the cache takes.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="expiry"/> is out of range.</exception>
    /// <exception cref="InvalidOperationException">The item would pass a bound of the cache, or of what a reset
    /// writes back; nothing is written or kept.</exception>
    public void SeedItem(
        ReadOnlyMemory<byte> key,
        ReadOnlyMemory<byte> value,
        uint flags = 0,
        TimeSpan? expiry = null,
        bool keepOnReset = false)
    {
        ThrowIfNotASeed(key.Span, value.Length, expiry);
        var seed = new MemcachedKeptSeed(key.ToArray(), value.ToArray(), flags, expiry);
        var name = Name(key.Span);

        using var publication = journal.PublishOnDispose();

        lock (gate)
        {
            var now = NowAfterDueFlush();
            // Finding the older item removes it if it has expired, so its removal is published before the seed.
            Find(name, now, null);
            var item = ItemOf(seed, now);

            if (!HasRoomFor(name, item, now, null))
            {
                throw new InvalidOperationException("The memcached cache is full, so the item was not seeded.");
            }

            if (keepOnReset)
            {
                Keep(name, seed);
            }

            Hold(name, item with { Cas = ++lastCas });
            Interlocked.Increment(ref storedItemCount);
            journal.Note(StoreChange.Seeded, MemcachedKeyNames.Of(key.Span), value.Length, null);
        }
    }

    /// <summary>
    /// The live item under <paramref name="key"/> as a test reads it: publishes nothing and removes nothing.
    /// </summary>
    /// <param name="key">The key.</param>
    /// <returns>A copy of the item, or <see langword="null"/> when there is none.</returns>
    public MemcachedItem? ReadItem(ReadOnlyMemory<byte> key)
    {
        var name = Name(key.Span);

        lock (gate)
        {
            var now = timeProvider.GetUtcNow();

            return !IsFlushDue(now) && items.TryGetValue(name, out var item) && !item.IsExpiredAt(now)
                ? item with { Key = item.Key.ToArray(), Value = item.Value.ToArray() }
                : null;
        }
    }

    /// <summary>
    /// Lists the live items whose key matches a glob, in ordinal order of the key bytes, one page at a time,
    /// without their values: publishes nothing and removes nothing.
    /// </summary>
    /// <param name="pattern">The glob, read as Redis reads <c>KEYS</c>, one character for each byte (Latin-1);
    /// <c>*</c> lists every item.</param>
    /// <param name="after">The last key seen; keys ordered after it are listed. Empty starts at the first.</param>
    /// <param name="limit">The most items to return, at least 1.</param>
    /// <returns>The page.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="pattern"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="limit"/> is below 1.</exception>
    public MemcachedItemPage ListItems(string pattern, ReadOnlyMemory<byte> after, int limit)
    {
        ArgumentNullException.ThrowIfNull(pattern);
        ArgumentOutOfRangeException.ThrowIfLessThan(limit, 1);
        var afterName = Name(after.Span);

        lock (gate)
        {
            var matching = LiveEntries(timeProvider.GetUtcNow())
                .Where(entry => string.CompareOrdinal(entry.Key, afterName) > 0 && MemcachedGlobPattern.IsMatch(pattern, entry.Key))
                .OrderBy(entry => entry.Key, StringComparer.Ordinal)
                .Take(limit + 1)
                .ToList();

            return new MemcachedItemPage([.. matching.Take(limit).Select(entry => InfoOf(entry.Value))], matching.Count > limit);
        }
    }

    /// <summary>
    /// Empties the cache, drops a pending <c>flush_all</c> and writes the kept seeds back, their expiry
    /// measured again, then publishes one <see cref="StoreChange.Reset"/>. The <c>cas</c> numbers go on from
    /// where they were.
    /// </summary>
    public void Reset()
    {
        using var publication = journal.PublishOnDispose();

        lock (gate)
        {
            var now = NowAfterDueFlush();
            flushAt = null;
            Clear();

            foreach (var (name, seed) in keptSeeds.InOrderFirstKept)
            {
                Hold(name, ItemOf(seed, now) with { Cas = ++lastCas });
            }

            journal.Note(StoreChange.Reset, string.Empty, 0, null);
        }
    }

    /// <summary>Copies every live item. Changes nothing and publishes nothing.</summary>
    /// <param name="maxBytes">The most key and value bytes the snapshot may hold; at least 0.</param>
    /// <returns>The snapshot.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="maxBytes"/> is negative.</exception>
    /// <exception cref="InvalidOperationException">The cache holds more than <paramref name="maxBytes"/>.</exception>
    public MemcachedSnapshot TakeSnapshot(long maxBytes = DefaultMaxSnapshotBytes)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(maxBytes);

        lock (gate)
        {
            // An item is never changed in place, so the items themselves are the copy.
            var live = LiveEntries(timeProvider.GetUtcNow()).ToList();
            var liveBytes = live.Sum(entry => entry.Value.HeldByteCount);

            return liveBytes <= maxBytes
                ? new MemcachedSnapshot(this, liveBytes, live)
                : throw new InvalidOperationException(
                    $"The memcached cache holds {liveBytes} bytes, more than the {maxBytes} a snapshot may hold.");
        }
    }

    /// <summary>
    /// Replaces the items with <paramref name="snapshot"/>'s, drops a pending <c>flush_all</c> and publishes
    /// one <see cref="StoreChange.Restored"/> with the restored bytes. The <c>cas</c> numbers go on from
    /// where they were.
    /// </summary>
    /// <param name="snapshot">A snapshot this cache took.</param>
    /// <exception cref="ArgumentNullException"><paramref name="snapshot"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException"><paramref name="snapshot"/> was taken from another cache.</exception>
    public void Restore(MemcachedSnapshot snapshot)
    {
        ArgumentNullException.ThrowIfNull(snapshot);

        if (snapshot.Source != this)
        {
            throw new ArgumentException("The snapshot was taken from another memcached cache.", nameof(snapshot));
        }

        using var publication = journal.PublishOnDispose();

        lock (gate)
        {
            NowAfterDueFlush();
            flushAt = null;
            Clear();

            foreach (var (name, item) in snapshot.Entries)
            {
                Hold(name, item);
            }

            journal.Note(StoreChange.Restored, string.Empty, snapshot.ByteCount, null);
        }
    }

    private static void ThrowIfNotASeed(ReadOnlySpan<byte> key, int valueByteCount, TimeSpan? expiry)
    {
        if (key.Length is 0 or > MaxSeedKeyByteCount || key.IndexOfAny(" \r\n"u8) >= 0)
        {
            throw new ArgumentException("A key is 1 to 250 bytes with no space, carriage return or line feed.", nameof(key));
        }

        if (valueByteCount > LargestValueByteCount)
        {
            throw new ArgumentException($"A value holds at most {LargestValueByteCount} bytes.", "value");
        }

        if (expiry is { } lifetime)
        {
            ArgumentOutOfRangeException.ThrowIfLessThan(lifetime, TimeSpan.FromMilliseconds(1), nameof(expiry));
            ArgumentOutOfRangeException.ThrowIfGreaterThan(lifetime, MaxSeedExpiry, nameof(expiry));
        }
    }

    private static MemcachedItem ItemOf(MemcachedKeptSeed seed, DateTimeOffset now) =>
        new(seed.Key, seed.Value, seed.Flags, 0, now + seed.Lifetime);

    private static MemcachedItemInfo InfoOf(MemcachedItem item) =>
        new(item.Key.ToArray(), item.Flags, item.Cas, item.Value.Length, item.ExpiresAt);

    private void Keep(string name, MemcachedKeptSeed seed)
    {
        if (keptSeeds.WouldPass(name, seed, itemBound, byteBound))
        {
            throw new InvalidOperationException(
                "The items a memcached reset writes back are at the cache's bounds, so the item was not seeded.");
        }

        keptSeeds.Keep(name, seed);
    }
}
