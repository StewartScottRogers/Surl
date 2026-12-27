using System.Globalization;
using System.Text;
using Surl.Extended.Protocol.Memcached;
using Surl.Protocol.Abstractions;

namespace Surl.Composition.Stores;

/// <summary>
/// Joins the composed memcached items to whole-instance reset, snapshot and restore as the <c>memcached</c> store
/// and describes its seed, read and list operations as data (ADR-0234 decision 11). The items are held in memory
/// only, so the store is never loaded or saved.
/// </summary>
public static class MemcachedItemsStoreRegistration
{
    private const int DefaultListLimit = 100;
    private const int MaxListLimit = 1000;

    /// <summary>
    /// Describes <c>set_item</c> (a <see cref="StoreOperationKind.Seed"/>), <c>read_item</c> and <c>list_items</c>
    /// over <paramref name="items"/>, answering as <c>ComposedStores.SeedMemcachedItem</c>,
    /// <c>ComposedStores.ReadMemcachedItem</c> and <c>ComposedStores.ListMemcachedItems</c> do.
    /// </summary>
    /// <param name="items">The items the operations run over.</param>
    /// <returns>The three operations, in that order.</returns>
    public static IReadOnlyList<StoreOperation> Operations(MemcachedItems items) =>
    [
        new StoreOperation(
            "set_item",
            StoreOperationKind.Seed,
            "Writes one item, replacing the one under the key; a reset drops it unless keep_on_reset is set.",
            [
                new StoreArgument("key", StoreArgumentType.Bytes, true, "The key, 1 to 250 bytes with no space, carriage return or line feed."),
                new StoreArgument("value", StoreArgumentType.Bytes, true, "The value, at most 1048576 bytes."),
                new StoreArgument("flags", StoreArgumentType.Integer, false, "The number a client reads with the value, 0 to 4294967295 (default 0)."),
                new StoreArgument("expiry_milliseconds", StoreArgumentType.Integer, false, "How long the item lives, in milliseconds, 1 to 31536000000; it never expires when absent."),
                new StoreArgument("keep_on_reset", StoreArgumentType.Flag, false, "Whether a reset writes the item back."),
            ],
            (arguments, _, cancellationToken) => RunSetItem(items, arguments, cancellationToken)),
        new StoreOperation(
            "read_item",
            StoreOperationKind.Read,
            "Reads one live item: its value, flags, cas number, size and expiry.",
            [new StoreArgument("key", StoreArgumentType.Bytes, true, "The key's bytes.")],
            (arguments, writer, _) => RunReadItem(items, arguments, writer)),
        new StoreOperation(
            "list_items",
            StoreOperationKind.List,
            "Lists live items whose key matches a glob in ordinal order of the key bytes, one page at a time, without values.",
            [
                new StoreArgument("pattern", StoreArgumentType.Text, true, "The glob, read as Redis reads KEYS; * lists every item."),
                new StoreArgument("after", StoreArgumentType.Bytes, false, "The last key seen; absent starts at the first."),
                new StoreArgument("limit", StoreArgumentType.Integer, false, "The most items to return, 1 to 1000 (default 100)."),
            ],
            (arguments, writer, _) => RunListItems(items, arguments, writer)),
    ];

    /// <summary>
    /// Builds the store that resets, snapshots and restores <paramref name="items"/>; the items publish one
    /// <see cref="StoreChange.Reset"/> or <see cref="StoreChange.Restored"/> per run themselves.
    /// </summary>
    /// <param name="items">The items the composed <c>memcached</c> and <c>memcacheds</c> server holds.</param>
    /// <returns>The store, which describes <see cref="Operations"/>.</returns>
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
            Operations = Operations(items),
            Subject = items,
        };
    }

    /// <summary>Reads one item as <c>ComposedStores.ReadMemcachedItem</c> answers it, for items that may not be held.</summary>
    /// <param name="items">The items, or <see langword="null"/> when none are held.</param>
    /// <param name="key">The key's bytes.</param>
    /// <returns>The outcome.</returns>
    public static ComposedReadResult<MemcachedItem> Read(MemcachedItems? items, ReadOnlyMemory<byte> key) =>
        items?.ReadItem(key) is { } item
            ? ComposedReadResult<MemcachedItem>.Of(item)
            : ComposedReadResult<MemcachedItem>.Failed(ComposedReadOutcome.NotFound, "No such key.");

    /// <summary>Lists items as <c>ComposedStores.ListMemcachedItems</c> answers it, for items that may not be held.</summary>
    /// <param name="items">The items, or <see langword="null"/> when none are held.</param>
    /// <param name="pattern">The glob, matched against the key bytes as its UTF-8 bytes.</param>
    /// <param name="after">The last key seen.</param>
    /// <param name="limit">The most items to return.</param>
    /// <returns>The page, or a refusal.</returns>
    public static ComposedReadResult<MemcachedItemPage> List(MemcachedItems? items, string pattern, ReadOnlyMemory<byte> after, int limit)
    {
        ArgumentNullException.ThrowIfNull(pattern);
        if (limit is < 1 or > MaxListLimit)
        {
            return ComposedReadResult<MemcachedItemPage>.Failed(ComposedReadOutcome.Refused, "The limit must be 1 to 1000.");
        }

        // The items match one character for each byte, so the pattern is given as its UTF-8 bytes.
        var bytePattern = Encoding.Latin1.GetString(Encoding.UTF8.GetBytes(pattern));
        return ComposedReadResult<MemcachedItemPage>.Of(items?.ListItems(bytePattern, after, limit) ?? new MemcachedItemPage([], false));
    }

    /// <summary>Writes one item as <c>ComposedStores.SeedMemcachedItem</c> does, for items that may not be held.</summary>
    /// <param name="items">The items, or <see langword="null"/> when none are held.</param>
    /// <param name="key">The key.</param>
    /// <param name="value">The value.</param>
    /// <param name="flags">The number a client reads with the value.</param>
    /// <param name="expiry">How long the item lives, or <see langword="null"/>.</param>
    /// <param name="keepOnReset">Whether a reset writes the item back.</param>
    /// <exception cref="ArgumentException">The key, value or expiry is not one the cache takes.</exception>
    /// <exception cref="InvalidOperationException">No items are held, or the cache is at a bound.</exception>
    public static void Seed(MemcachedItems? items, ReadOnlyMemory<byte> key, ReadOnlyMemory<byte> value, uint flags, TimeSpan? expiry, bool keepOnReset)
    {
        var held = items ?? throw new InvalidOperationException("This instance holds no memcached items.");
        held.SeedItem(key, value, flags, expiry, keepOnReset);
    }

    private static Task RunSetItem(MemcachedItems items, StoreArgumentValues arguments, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var flags = arguments.Integer("flags") ?? 0;
        if (flags is < 0 or > uint.MaxValue)
        {
            throw new StoreArgumentException("The flags must be 0 to 4294967295.");
        }

        try
        {
            var expiry = arguments.Integer("expiry_milliseconds") is { } milliseconds ? TimeSpan.FromMilliseconds(milliseconds) : (TimeSpan?)null;
            Seed(items, arguments.Bytes("key"), arguments.Bytes("value"), (uint)flags, expiry, arguments.Flag("keep_on_reset"));
            return Task.CompletedTask;
        }
        catch (ArgumentException refusal)
        {
            throw new StoreArgumentException(refusal.Message);
        }
        catch (InvalidOperationException refusal)
        {
            throw new StoreOperationRefusedException(refusal.Message);
        }
    }

    private static Task RunReadItem(MemcachedItems items, StoreArgumentValues arguments, IStoreResultWriter writer)
    {
        var read = Read(items, arguments.Bytes("key"));
        if (!read.IsFound)
        {
            throw new StoreOperationRefusedException(read.Reason!);
        }

        var item = read.Value!;
        WriteFacts(writer, new MemcachedItemInfo(item.Key, item.Flags, item.Cas, item.Value.Length, item.ExpiresAt));
        writer.Bytes("value", item.Value);
        return Task.CompletedTask;
    }

    private static Task RunListItems(MemcachedItems items, StoreArgumentValues arguments, IStoreResultWriter writer)
    {
        var limit = (int)Math.Clamp(arguments.Integer("limit") ?? DefaultListLimit, 0, MaxListLimit + 1);
        var page = List(items, arguments.Text("pattern")!, arguments.Bytes("after"), limit);
        if (!page.IsFound)
        {
            throw new StoreOperationRefusedException(page.Reason!);
        }

        writer.Flag("has_more", page.Value!.HasMore);
        writer.BeginList("items");
        foreach (var info in page.Value.Items)
        {
            writer.BeginItem();
            WriteFacts(writer, info);
            writer.EndItem();
        }

        writer.EndList();
        return Task.CompletedTask;
    }

    private static void WriteFacts(IStoreResultWriter writer, MemcachedItemInfo info)
    {
        writer.Bytes("key", info.Key);
        writer.Number("flags", info.Flags);
        writer.Number("cas", (long)info.Cas);
        writer.Number("byte_count", info.ByteCount);
        writer.Text("expires_at", info.ExpiresAt?.ToString("O", CultureInfo.InvariantCulture));
    }
}
