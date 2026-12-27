using System.Globalization;
using System.Text;
using Surl.Protocol.Abstractions;

namespace Surl.Extended.Protocol.Memcached;

/// <summary>
/// The cache's items in memory (ADR-0234 decision 3), shared by every connection: each operation is
/// atomic. Nothing is removed to make room; an expired or flushed item holds none. Time comes from
/// the <see cref="TimeProvider"/> given.
/// </summary>
/// <remarks>
/// Each change is published as a <see cref="StoreChangedEvent"/> of the store <see cref="StoreName"/>
/// (ADR-0234 decision 8), in the order made and after the item lock is released, naming the exchange whose
/// command made or observed it. No event holds a value. A test seeds, reads, lists, resets, snapshots and
/// restores the items from outside the protocol (decision 11).
/// </remarks>
public sealed partial class MemcachedItems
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

    // The exchange whose flush_all is pending.
    private long? flushExchangeId;
    private readonly MemcachedItemsJournal journal;

    // No item expires before this instant, so there is nothing to sweep until then.
    private DateTimeOffset earliestExpiry = DateTimeOffset.MaxValue;

    /// <summary>Creates an empty cache.</summary>
    /// <param name="timeProvider">The clock expiries and flush delays are measured on.</param>
    /// <param name="events">Where each change is published.</param>
    /// <param name="maxUploadBytes"><c>--max-filesize</c>, which lowers the value limit when it is smaller; 0 for none.</param>
    public MemcachedItems(TimeProvider timeProvider, ISurlEventPublisher events, long maxUploadBytes = 0)
        : this(timeProvider, maxUploadBytes, MaxItemCount, MaxByteCount, events ?? throw new ArgumentNullException(nameof(events)))
    {
    }

    /// <summary>Creates an empty cache that publishes nowhere, for tests.</summary>
    internal MemcachedItems(TimeProvider timeProvider, long maxUploadBytes = 0)
        : this(timeProvider, DiscardingSurlEventPublisher.Instance, maxUploadBytes)
    {
    }

    /// <summary>Creates an empty cache with the given bounds, for tests of them.</summary>
    internal MemcachedItems(
        TimeProvider timeProvider, long maxUploadBytes, int itemBound, long byteBound, ISurlEventPublisher? events = null)
    {
        ArgumentNullException.ThrowIfNull(timeProvider);
        ArgumentOutOfRangeException.ThrowIfNegative(maxUploadBytes);
        this.timeProvider = timeProvider;
        this.itemBound = itemBound;
        this.byteBound = byteBound;
        journal = new MemcachedItemsJournal(events ?? DiscardingSurlEventPublisher.Instance);
        MaxValueByteCount = maxUploadBytes == 0 ? LargestValueByteCount : (int)Math.Min(maxUploadBytes, LargestValueByteCount);
    }

    /// <summary>The name the items' changes are published under.</summary>
    public static StoreName StoreName { get; } = new("memcached");

    /// <summary>The most bytes one value may hold.</summary>
    public int MaxValueByteCount { get; }

    /// <summary>How many live items are held. Reading it publishes nothing and removes nothing.</summary>
    public int ItemCount
    {
        get
        {
            lock (gate)
            {
                return LiveEntries(timeProvider.GetUtcNow()).Count();
            }
        }
    }

    /// <summary>How many key and value bytes the live items hold. Reading it publishes nothing and removes nothing.</summary>
    public long ByteCount
    {
        get
        {
            lock (gate)
            {
                return LiveEntries(timeProvider.GetUtcNow()).Sum(entry => entry.Value.HeldByteCount);
            }
        }
    }

    /// <summary>How many values storage commands and seeds have stored since the cache was made.</summary>
    public long StoredItemCount => Interlocked.Read(ref storedItemCount);

    /// <summary>The item under <paramref name="key"/>, or <see langword="null"/>, for a client's command.</summary>
    /// <param name="key">The key.</param>
    /// <param name="exchangeId">The exchange of the command, named by the removal of an expired item found.</param>
    public MemcachedItem? Get(ReadOnlySpan<byte> key, long? exchangeId = null)
    {
        var name = Name(key);
        using var publication = journal.PublishOnDispose();

        lock (gate)
        {
            return Find(name, NowAfterDueFlush(), exchangeId);
        }
    }

    /// <summary><c>set</c>. A refused one removes the older item under the key.</summary>
    /// <param name="key">The key.</param>
    /// <param name="flags">The client's number.</param>
    /// <param name="expTime">The <c>exptime</c>.</param>
    /// <param name="value">The value, which is copied.</param>
    /// <param name="exchangeId">The exchange of the command, which the changes published name.</param>
    public MemcachedStoreOutcome Set(
        ReadOnlySpan<byte> key, uint flags, int expTime, ReadOnlySpan<byte> value, long? exchangeId = null)
    {
        using var publication = journal.PublishOnDispose();

        lock (gate)
        {
            var outcome = StoreUnderGate(key, flags, expTime, value, _ => null, exchangeId);

            if (outcome != MemcachedStoreOutcome.Stored)
            {
                RemoveLive(Name(key), NowAfterDueFlush(), exchangeId);
            }

            return outcome;
        }
    }

    /// <summary><c>add</c>: stores only under an absent key.</summary>
    /// <inheritdoc cref="Set"/>
    public MemcachedStoreOutcome Add(
        ReadOnlySpan<byte> key, uint flags, int expTime, ReadOnlySpan<byte> value, long? exchangeId = null) =>
        StoreUnlessRefused(
            key, flags, expTime, value, older => older is null ? null : MemcachedStoreOutcome.NotStored, exchangeId);

    /// <summary><c>replace</c>: stores only under a present key.</summary>
    /// <inheritdoc cref="Set"/>
    public MemcachedStoreOutcome Replace(
        ReadOnlySpan<byte> key, uint flags, int expTime, ReadOnlySpan<byte> value, long? exchangeId = null) =>
        StoreUnlessRefused(
            key, flags, expTime, value, older => older is null ? MemcachedStoreOutcome.NotStored : null, exchangeId);

    /// <summary><c>cas</c>: stores only over the item whose number is <paramref name="unique"/>.</summary>
    /// <param name="key">The key.</param>
    /// <param name="flags">The client's number.</param>
    /// <param name="expTime">The <c>exptime</c>.</param>
    /// <param name="value">The value, which is copied.</param>
    /// <param name="unique">The number the client last read.</param>
    /// <param name="exchangeId">The exchange of the command, which the changes published name.</param>
    public MemcachedStoreOutcome CompareAndSet(
        ReadOnlySpan<byte> key,
        uint flags,
        int expTime,
        ReadOnlySpan<byte> value,
        ulong unique,
        long? exchangeId = null) =>
        StoreUnlessRefused(key, flags, expTime, value, older => RefusalToCompareAndSet(older, unique), exchangeId);

    /// <summary><c>append</c>: joins <paramref name="suffix"/> after the value, keeping flags and expiry.</summary>
    /// <param name="key">The key.</param>
    /// <param name="suffix">The bytes joined.</param>
    /// <param name="exchangeId">The exchange of the command, which the changes published name.</param>
    public MemcachedStoreOutcome Append(ReadOnlySpan<byte> key, ReadOnlySpan<byte> suffix, long? exchangeId = null) =>
        Join(key, [], suffix, exchangeId);

    /// <summary><c>prepend</c>: joins <paramref name="prefix"/> before the value, keeping flags and expiry.</summary>
    /// <param name="key">The key.</param>
    /// <param name="prefix">The bytes joined.</param>
    /// <param name="exchangeId">The exchange of the command, which the changes published name.</param>
    public MemcachedStoreOutcome Prepend(ReadOnlySpan<byte> key, ReadOnlySpan<byte> prefix, long? exchangeId = null) =>
        Join(key, prefix, [], exchangeId);

    /// <summary><c>delete</c>.</summary>
    /// <param name="key">The key.</param>
    /// <param name="exchangeId">The exchange of the command, which the changes published name.</param>
    /// <returns><see langword="false"/> when there was no item.</returns>
    public bool Delete(ReadOnlySpan<byte> key, long? exchangeId = null)
    {
        var name = Name(key);
        using var publication = journal.PublishOnDispose();

        lock (gate)
        {
            return RemoveLive(name, NowAfterDueFlush(), exchangeId);
        }
    }

    /// <summary><c>incr</c>, wrapping at 2^64.</summary>
    /// <param name="key">The key.</param>
    /// <param name="delta">The number added.</param>
    /// <param name="exchangeId">The exchange of the command, which the changes published name.</param>
    public MemcachedArithmeticOutcome Increment(ReadOnlySpan<byte> key, ulong delta, long? exchangeId = null) =>
        ChangeNumber(key, number => unchecked(number + delta), exchangeId);

    /// <summary><c>decr</c>, stopping at 0.</summary>
    /// <param name="key">The key.</param>
    /// <param name="delta">The number taken.</param>
    /// <param name="exchangeId">The exchange of the command, which the changes published name.</param>
    public MemcachedArithmeticOutcome Decrement(ReadOnlySpan<byte> key, ulong delta, long? exchangeId = null) =>
        ChangeNumber(key, number => number - Math.Min(number, delta), exchangeId);

    /// <summary><c>touch</c>: sets the expiry, keeping the <c>cas</c> number.</summary>
    /// <param name="key">The key.</param>
    /// <param name="expTime">The <c>exptime</c>.</param>
    /// <param name="exchangeId">The exchange of the command, which the changes published name.</param>
    /// <returns><see langword="false"/> when there was no item.</returns>
    public bool Touch(ReadOnlySpan<byte> key, int expTime, long? exchangeId = null) =>
        GetAndTouch(key, expTime, exchangeId) is not null;

    /// <summary><c>gat</c>: sets the expiry and gives the item, even when the new expiry has already passed.</summary>
    /// <param name="key">The key.</param>
    /// <param name="expTime">The <c>exptime</c>.</param>
    /// <param name="exchangeId">The exchange of the command, which the changes published name.</param>
    public MemcachedItem? GetAndTouch(ReadOnlySpan<byte> key, int expTime, long? exchangeId = null)
    {
        var name = Name(key);
        using var publication = journal.PublishOnDispose();

        lock (gate)
        {
            var now = NowAfterDueFlush();

            if (Find(name, now, exchangeId) is not { } item)
            {
                return null;
            }

            var touched = item with { ExpiresAt = MemcachedExpiry.DeadlineOf(expTime, now) };

            if (touched.ExpiresAt != item.ExpiresAt)
            {
                Hold(name, touched);
                NoteWritten(touched, exchangeId);
            }

            return touched;
        }
    }

    /// <summary>
    /// <c>flush_all</c>: removes every item now, or, for a positive delay, every item stored before
    /// the instant it gives. It replaces a pending one.
    /// </summary>
    /// <param name="delay">The delay, read as an <c>exptime</c> is.</param>
    /// <param name="exchangeId">The exchange of the command, which the removal published names, whenever it
    /// takes effect.</param>
    public void FlushAll(int delay, long? exchangeId = null)
    {
        using var publication = journal.PublishOnDispose();

        lock (gate)
        {
            var now = NowAfterDueFlush();
            flushAt = delay > 0 ? MemcachedExpiry.DeadlineOf(delay, now) : now;
            flushExchangeId = exchangeId;
            FlushIfDue(now);
        }
    }

    /// <summary>
    /// Removes the expired items, each published as a removal <paramref name="exchangeId"/> observed, and
    /// counts the rest, as a client's <c>stats</c> does.
    /// </summary>
    internal (int ItemCount, long ByteCount) RemoveExpiredAndCount(long? exchangeId)
    {
        using var publication = journal.PublishOnDispose();

        lock (gate)
        {
            RemoveExpired(NowAfterDueFlush(), exchangeId);
            return (items.Count, byteCount);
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

    // Every operation that changes the cache starts here, so a flush that is due happens before the operation does.
    private DateTimeOffset NowAfterDueFlush()
    {
        var now = timeProvider.GetUtcNow();
        FlushIfDue(now);
        return now;
    }

    private bool IsFlushDue(DateTimeOffset now) => now >= flushAt;

    private void FlushIfDue(DateTimeOffset now)
    {
        if (!IsFlushDue(now))
        {
            return;
        }

        var due = flushAt!.Value;

        // A flush that removes no item changes nothing, so publishes nothing.
        if (items.Values.Any(item => !item.IsExpiredAt(due)))
        {
            journal.Note(StoreChange.Deleted, string.Empty, null, flushExchangeId);
        }

        flushAt = null;
        Clear();
    }

    // The items a reader sees at an instant, without removing the others.
    private IEnumerable<KeyValuePair<string, MemcachedItem>> LiveEntries(DateTimeOffset now) =>
        IsFlushDue(now) ? [] : items.Where(entry => !entry.Value.IsExpiredAt(now));

    private void Clear()
    {
        items.Clear();
        byteCount = 0;
        earliestExpiry = DateTimeOffset.MaxValue;
    }

    private MemcachedItem? Find(string name, DateTimeOffset now, long? exchangeId)
    {
        if (!items.TryGetValue(name, out var item))
        {
            return null;
        }

        if (!item.IsExpiredAt(now))
        {
            return item;
        }

        RemoveAndNote(name, item, exchangeId);
        return null;
    }

    private bool RemoveLive(string name, DateTimeOffset now, long? exchangeId)
    {
        if (Find(name, now, exchangeId) is not { } item)
        {
            return false;
        }

        RemoveAndNote(name, item, exchangeId);
        return true;
    }

    private void RemoveAndNote(string name, MemcachedItem item, long? exchangeId)
    {
        items.Remove(name);
        byteCount -= item.HeldByteCount;
        journal.Note(StoreChange.Deleted, MemcachedKeyNames.Of(item.Key.Span), null, exchangeId);
    }

    private void NoteWritten(MemcachedItem item, long? exchangeId) =>
        journal.Note(StoreChange.Written, MemcachedKeyNames.Of(item.Key.Span), item.Value.Length, exchangeId);

    private void Hold(string name, MemcachedItem item)
    {
        byteCount += item.HeldByteCount - (items.GetValueOrDefault(name)?.HeldByteCount ?? 0);
        items[name] = item;

        if (item.ExpiresAt < earliestExpiry)
        {
            earliestExpiry = item.ExpiresAt.Value;
        }
    }

    private void RemoveExpired(DateTimeOffset now, long? exchangeId)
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
                RemoveAndNote(name, item, exchangeId);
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

    // Whether the item fits, once expired items are removed if it would not fit beside them.
    private bool HasRoomFor(string name, MemcachedItem item, DateTimeOffset now, long? exchangeId)
    {
        if (!PassesABound(name, item))
        {
            return true;
        }

        RemoveExpired(now, exchangeId);
        return !PassesABound(name, item);
    }

    // Stores the item under the next cas number, unless it passes a bound that expired items do not free.
    private bool TryStore(string name, MemcachedItem item, DateTimeOffset now, long? exchangeId)
    {
        if (!HasRoomFor(name, item, now, exchangeId))
        {
            return false;
        }

        Hold(name, item with { Cas = ++lastCas });
        NoteWritten(item, exchangeId);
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
        Func<MemcachedItem?, MemcachedStoreOutcome?> conditionRefusal,
        long? exchangeId)
    {
        using var publication = journal.PublishOnDispose();

        lock (gate)
        {
            return StoreUnderGate(key, flags, expTime, value, conditionRefusal, exchangeId);
        }
    }

    private MemcachedStoreOutcome StoreUnderGate(
        ReadOnlySpan<byte> key,
        uint flags,
        int expTime,
        ReadOnlySpan<byte> value,
        Func<MemcachedItem?, MemcachedStoreOutcome?> conditionRefusal,
        long? exchangeId)
    {
        if (value.Length > MaxValueByteCount)
        {
            return MemcachedStoreOutcome.ValueTooLarge;
        }

        var name = Name(key);
        var now = NowAfterDueFlush();

        if (conditionRefusal(Find(name, now, exchangeId)) is { } refusal)
        {
            return refusal;
        }

        var item = new MemcachedItem(key.ToArray(), value.ToArray(), flags, 0, MemcachedExpiry.DeadlineOf(expTime, now));
        return CountStored(TryStore(name, item, now, exchangeId), MemcachedStoreOutcome.OutOfMemory);
    }

    private MemcachedStoreOutcome Join(
        ReadOnlySpan<byte> key, ReadOnlySpan<byte> prefix, ReadOnlySpan<byte> suffix, long? exchangeId)
    {
        var name = Name(key);
        using var publication = journal.PublishOnDispose();

        lock (gate)
        {
            var now = NowAfterDueFlush();

            if (Find(name, now, exchangeId) is not { } item
                || prefix.Length + (long)item.Value.Length + suffix.Length > MaxValueByteCount)
            {
                return MemcachedStoreOutcome.NotStored;
            }

            byte[] joined = [.. prefix, .. item.Value.Span, .. suffix];
            return CountStored(
                TryStore(name, item with { Value = joined }, now, exchangeId), MemcachedStoreOutcome.NotStored);
        }
    }

    private MemcachedArithmeticOutcome ChangeNumber(ReadOnlySpan<byte> key, Func<ulong, ulong> change, long? exchangeId)
    {
        var name = Name(key);
        using var publication = journal.PublishOnDispose();

        lock (gate)
        {
            var now = NowAfterDueFlush();

            if (Find(name, now, exchangeId) is not { } item)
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

            return TryStore(name, item with { Value = Encoding.ASCII.GetBytes(text) }, now, exchangeId)
                ? new(MemcachedArithmeticKind.Changed, changed)
                : new(MemcachedArithmeticKind.OutOfMemory);
        }
    }
}
