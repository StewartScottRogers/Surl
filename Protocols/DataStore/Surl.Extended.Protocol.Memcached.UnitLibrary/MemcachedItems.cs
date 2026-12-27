using System.Globalization;
using System.Text;

namespace Surl.Extended.Protocol.Memcached;

/// <summary>
/// The cache's items in memory (ADR-0234 decision 3), shared by every connection: each operation is
/// atomic. Nothing is removed to make room; an expired or flushed item holds none. Time comes from
/// the <see cref="TimeProvider"/> given.
/// </summary>
public sealed class MemcachedItems
{
    /// <summary>The most bytes one value may hold, whatever <c>--max-filesize</c> says: 1 MiB.</summary>
    public const int LargestValueByteCount = 1048576;

    /// <summary>The most key and value bytes held: 64 MiB.</summary>
    public const long MaxByteCount = 64L * 1024 * 1024;

    /// <summary>The most items held.</summary>
    public const int MaxItemCount = 1_000_000;

    private readonly TimeProvider timeProvider;
    private readonly int itemBound;
    private readonly long byteBound;
    private readonly Lock gate = new();

    // Keys are Latin-1 strings, one character for each byte.
    private readonly Dictionary<string, MemcachedItem> items = new(StringComparer.Ordinal);
    private long byteCount;
    private ulong lastCas;
    private long storedItemCount;
    private DateTimeOffset? flushAt;

    // No item expires before this instant, so there is nothing to sweep until then.
    private DateTimeOffset earliestExpiry = DateTimeOffset.MaxValue;

    /// <summary>Creates an empty cache.</summary>
    /// <param name="timeProvider">The clock expiries and flush delays are measured on.</param>
    /// <param name="maxUploadBytes"><c>--max-filesize</c>, which lowers the value limit when it is smaller; 0 for none.</param>
    public MemcachedItems(TimeProvider timeProvider, long maxUploadBytes = 0)
        : this(timeProvider, maxUploadBytes, MaxItemCount, MaxByteCount)
    {
    }

    /// <summary>Creates an empty cache with the given bounds, for tests of them.</summary>
    internal MemcachedItems(TimeProvider timeProvider, long maxUploadBytes, int itemBound, long byteBound)
    {
        ArgumentNullException.ThrowIfNull(timeProvider);
        ArgumentOutOfRangeException.ThrowIfNegative(maxUploadBytes);
        this.timeProvider = timeProvider;
        this.itemBound = itemBound;
        this.byteBound = byteBound;
        MaxValueByteCount = maxUploadBytes == 0 ? LargestValueByteCount : (int)Math.Min(maxUploadBytes, LargestValueByteCount);
    }

    /// <summary>The most bytes one value may hold.</summary>
    public int MaxValueByteCount { get; }

    /// <summary>How many live items are held.</summary>
    public int ItemCount
    {
        get
        {
            lock (gate)
            {
                RemoveExpired(Now());
                return items.Count;
            }
        }
    }

    /// <summary>How many key and value bytes the live items hold.</summary>
    public long ByteCount
    {
        get
        {
            lock (gate)
            {
                RemoveExpired(Now());
                return byteCount;
            }
        }
    }

    /// <summary>How many values storage commands have stored since the cache was made.</summary>
    public long StoredItemCount => Interlocked.Read(ref storedItemCount);

    /// <summary>The item under <paramref name="key"/>, or <see langword="null"/>.</summary>
    /// <param name="key">The key.</param>
    public MemcachedItem? Get(ReadOnlySpan<byte> key)
    {
        var name = Name(key);

        lock (gate)
        {
            return Find(name, Now());
        }
    }

    /// <summary><c>set</c>. A refused one removes the older item under the key.</summary>
    /// <param name="key">The key.</param>
    /// <param name="flags">The client's number.</param>
    /// <param name="expTime">The <c>exptime</c>.</param>
    /// <param name="value">The value, which is copied.</param>
    public MemcachedStoreOutcome Set(ReadOnlySpan<byte> key, uint flags, int expTime, ReadOnlySpan<byte> value)
    {
        lock (gate)
        {
            var outcome = StoreUnlessRefused(key, flags, expTime, value, _ => null);

            if (outcome != MemcachedStoreOutcome.Stored)
            {
                Delete(key);
            }

            return outcome;
        }
    }

    /// <summary><c>add</c>: stores only under an absent key.</summary>
    /// <inheritdoc cref="Set"/>
    public MemcachedStoreOutcome Add(ReadOnlySpan<byte> key, uint flags, int expTime, ReadOnlySpan<byte> value) =>
        StoreUnlessRefused(key, flags, expTime, value, older => older is null ? null : MemcachedStoreOutcome.NotStored);

    /// <summary><c>replace</c>: stores only under a present key.</summary>
    /// <inheritdoc cref="Set"/>
    public MemcachedStoreOutcome Replace(ReadOnlySpan<byte> key, uint flags, int expTime, ReadOnlySpan<byte> value) =>
        StoreUnlessRefused(key, flags, expTime, value, older => older is null ? MemcachedStoreOutcome.NotStored : null);

    /// <summary><c>cas</c>: stores only over the item whose number is <paramref name="unique"/>.</summary>
    /// <param name="key">The key.</param>
    /// <param name="flags">The client's number.</param>
    /// <param name="expTime">The <c>exptime</c>.</param>
    /// <param name="value">The value, which is copied.</param>
    /// <param name="unique">The number the client last read.</param>
    public MemcachedStoreOutcome CompareAndSet(
        ReadOnlySpan<byte> key, uint flags, int expTime, ReadOnlySpan<byte> value, ulong unique) =>
        StoreUnlessRefused(key, flags, expTime, value, older => RefusalToCompareAndSet(older, unique));

    /// <summary><c>append</c>: joins <paramref name="suffix"/> after the value, keeping flags and expiry.</summary>
    /// <param name="key">The key.</param>
    /// <param name="suffix">The bytes joined.</param>
    public MemcachedStoreOutcome Append(ReadOnlySpan<byte> key, ReadOnlySpan<byte> suffix) => Join(key, [], suffix);

    /// <summary><c>prepend</c>: joins <paramref name="prefix"/> before the value, keeping flags and expiry.</summary>
    /// <param name="key">The key.</param>
    /// <param name="prefix">The bytes joined.</param>
    public MemcachedStoreOutcome Prepend(ReadOnlySpan<byte> key, ReadOnlySpan<byte> prefix) => Join(key, prefix, []);

    /// <summary><c>delete</c>.</summary>
    /// <param name="key">The key.</param>
    /// <returns><see langword="false"/> when there was no item.</returns>
    public bool Delete(ReadOnlySpan<byte> key)
    {
        var name = Name(key);

        lock (gate)
        {
            if (Find(name, Now()) is not { } item)
            {
                return false;
            }

            Remove(name, item);
            return true;
        }
    }

    /// <summary><c>incr</c>, wrapping at 2^64.</summary>
    /// <param name="key">The key.</param>
    /// <param name="delta">The number added.</param>
    public MemcachedArithmeticOutcome Increment(ReadOnlySpan<byte> key, ulong delta) =>
        ChangeNumber(key, number => unchecked(number + delta));

    /// <summary><c>decr</c>, stopping at 0.</summary>
    /// <param name="key">The key.</param>
    /// <param name="delta">The number taken.</param>
    public MemcachedArithmeticOutcome Decrement(ReadOnlySpan<byte> key, ulong delta) =>
        ChangeNumber(key, number => number - Math.Min(number, delta));

    /// <summary><c>touch</c>: sets the expiry, keeping the <c>cas</c> number.</summary>
    /// <param name="key">The key.</param>
    /// <param name="expTime">The <c>exptime</c>.</param>
    /// <returns><see langword="false"/> when there was no item.</returns>
    public bool Touch(ReadOnlySpan<byte> key, int expTime) => GetAndTouch(key, expTime) is not null;

    /// <summary><c>gat</c>: sets the expiry and gives the item, even when the new expiry has already passed.</summary>
    /// <param name="key">The key.</param>
    /// <param name="expTime">The <c>exptime</c>.</param>
    public MemcachedItem? GetAndTouch(ReadOnlySpan<byte> key, int expTime)
    {
        var name = Name(key);

        lock (gate)
        {
            var now = Now();

            if (Find(name, now) is not { } item)
            {
                return null;
            }

            var touched = item with { ExpiresAt = MemcachedExpiry.DeadlineOf(expTime, now) };
            Hold(name, touched);
            return touched;
        }
    }

    /// <summary>
    /// <c>flush_all</c>: removes every item now, or, for a positive delay, every item stored before
    /// the instant it gives. It replaces a pending one.
    /// </summary>
    /// <param name="delay">The delay, read as an <c>exptime</c> is.</param>
    public void FlushAll(int delay)
    {
        lock (gate)
        {
            var now = Now();
            flushAt = delay > 0 ? MemcachedExpiry.DeadlineOf(delay, now) : null;

            if (delay <= 0)
            {
                Clear();
            }
        }
    }

    private static string Name(ReadOnlySpan<byte> key) => Encoding.Latin1.GetString(key);

    private static MemcachedStoreOutcome? RefusalToCompareAndSet(MemcachedItem? older, ulong unique)
    {
        if (older is null)
        {
            return MemcachedStoreOutcome.NotFound;
        }

        return older.Cas == unique ? null : MemcachedStoreOutcome.Exists;
    }

    // Every operation starts here, so a flush that is due happens before the operation does.
    private DateTimeOffset Now()
    {
        var now = timeProvider.GetUtcNow();

        if (now >= flushAt)
        {
            flushAt = null;
            Clear();
        }

        return now;
    }

    private void Clear()
    {
        items.Clear();
        byteCount = 0;
        earliestExpiry = DateTimeOffset.MaxValue;
    }

    private MemcachedItem? Find(string name, DateTimeOffset now)
    {
        if (!items.TryGetValue(name, out var item))
        {
            return null;
        }

        if (!item.IsExpiredAt(now))
        {
            return item;
        }

        Remove(name, item);
        return null;
    }

    private void Remove(string name, MemcachedItem item)
    {
        items.Remove(name);
        byteCount -= item.HeldByteCount;
    }

    private void Hold(string name, MemcachedItem item)
    {
        byteCount += item.HeldByteCount - (items.GetValueOrDefault(name)?.HeldByteCount ?? 0);
        items[name] = item;

        if (item.ExpiresAt < earliestExpiry)
        {
            earliestExpiry = item.ExpiresAt.Value;
        }
    }

    private void RemoveExpired(DateTimeOffset now)
    {
        if (now < earliestExpiry)
        {
            return;
        }

        earliestExpiry = DateTimeOffset.MaxValue;

        foreach (var (name, item) in items)
        {
            if (item.IsExpiredAt(now))
            {
                Remove(name, item);
            }
            else if (item.ExpiresAt < earliestExpiry)
            {
                earliestExpiry = item.ExpiresAt.Value;
            }
        }
    }

    private bool PassesABound(string name, MemcachedItem item)
    {
        var older = items.GetValueOrDefault(name);
        return (older is null && items.Count >= itemBound)
            || byteCount - (older?.HeldByteCount ?? 0) + item.HeldByteCount > byteBound;
    }

    // Stores the item under the next cas number, unless it passes a bound that expired items do not free.
    private bool TryStore(string name, MemcachedItem item, DateTimeOffset now)
    {
        if (PassesABound(name, item))
        {
            RemoveExpired(now);

            if (PassesABound(name, item))
            {
                return false;
            }
        }

        Hold(name, item with { Cas = ++lastCas });
        return true;
    }

    private MemcachedStoreOutcome CountStored(bool stored, MemcachedStoreOutcome refusal)
    {
        if (!stored)
        {
            return refusal;
        }

        Interlocked.Increment(ref storedItemCount);
        return MemcachedStoreOutcome.Stored;
    }

    private MemcachedStoreOutcome StoreUnlessRefused(
        ReadOnlySpan<byte> key,
        uint flags,
        int expTime,
        ReadOnlySpan<byte> value,
        Func<MemcachedItem?, MemcachedStoreOutcome?> conditionRefusal)
    {
        if (value.Length > MaxValueByteCount)
        {
            return MemcachedStoreOutcome.ValueTooLarge;
        }

        var name = Name(key);

        lock (gate)
        {
            var now = Now();

            if (conditionRefusal(Find(name, now)) is { } refusal)
            {
                return refusal;
            }

            var item = new MemcachedItem(key.ToArray(), value.ToArray(), flags, 0, MemcachedExpiry.DeadlineOf(expTime, now));
            return CountStored(TryStore(name, item, now), MemcachedStoreOutcome.OutOfMemory);
        }
    }

    private MemcachedStoreOutcome Join(ReadOnlySpan<byte> key, ReadOnlySpan<byte> prefix, ReadOnlySpan<byte> suffix)
    {
        var name = Name(key);

        lock (gate)
        {
            var now = Now();

            if (Find(name, now) is not { } item || prefix.Length + (long)item.Value.Length + suffix.Length > MaxValueByteCount)
            {
                return MemcachedStoreOutcome.NotStored;
            }

            byte[] joined = [.. prefix, .. item.Value.Span, .. suffix];
            return CountStored(TryStore(name, item with { Value = joined }, now), MemcachedStoreOutcome.NotStored);
        }
    }

    private MemcachedArithmeticOutcome ChangeNumber(ReadOnlySpan<byte> key, Func<ulong, ulong> change)
    {
        var name = Name(key);

        lock (gate)
        {
            var now = Now();

            if (Find(name, now) is not { } item)
            {
                return new(MemcachedArithmeticKind.NotFound);
            }

            if (!MemcachedNumbers.TryReadStoredNumber(item.Value.Span, out var number))
            {
                return new(MemcachedArithmeticKind.NotNumeric);
            }

            var changed = change(number);
            // A shorter number is padded with spaces to the old length, as memcached does.
            var text = changed.ToString(CultureInfo.InvariantCulture).PadRight(item.Value.Length);

            return TryStore(name, item with { Value = Encoding.ASCII.GetBytes(text) }, now)
                ? new(MemcachedArithmeticKind.Changed, changed)
                : new(MemcachedArithmeticKind.OutOfMemory);
        }
    }
}
