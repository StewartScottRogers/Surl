using System.Globalization;
using Surl.Extended.Protocol.Redis;
using Surl.Protocol.Abstractions;

namespace Surl.Composition;

/// <summary>
/// Joins the composed Redis keyspace to whole-instance reset, snapshot and restore (ADR-0158 decisions 4 to 6) and
/// describes its seed, read and list operations as data (ADR-0200 decision 5, BL-2501). The keyspace is memory only,
/// so it is always controllable.
/// </summary>
internal static class RedisKeyspaceStoreRegistration
{
    private const int DefaultListLimit = 100;

    /// <summary>
    /// Describes <c>set_key</c> (a <see cref="StoreOperationKind.Seed"/>), <c>read_key</c> and <c>list_keys</c> over
    /// <paramref name="keyspace"/>, answering as <c>ComposedStores.SeedKeyAsync</c>, <see cref="ComposedStores.ReadKey"/>
    /// and <see cref="ComposedStores.ListKeys"/> do.
    /// </summary>
    /// <param name="keyspace">The keyspace the operations run over.</param>
    /// <returns>The three operations, in that order.</returns>
    public static IReadOnlyList<StoreOperation> Operations(RedisKeyspace keyspace) =>
    [
        new StoreOperation(
            "set_key",
            StoreOperationKind.Seed,
            "Writes one string key into a database; a reset drops it unless keep_on_reset is set.",
            [
                new StoreArgument("database", StoreArgumentType.Integer, true, "The database, 0 to 15."),
                new StoreArgument("key", StoreArgumentType.Bytes, true, "The key, at least 1 byte."),
                new StoreArgument("value", StoreArgumentType.Bytes, true, "The string value."),
                new StoreArgument("expiry_milliseconds", StoreArgumentType.Integer, false, "How long the key lives, in milliseconds; none when absent."),
                new StoreArgument("keep_on_reset", StoreArgumentType.Flag, false, "Whether a reset writes the key back."),
            ],
            (arguments, _, cancellationToken) => RunSetKey(keyspace, arguments, cancellationToken)),
        new StoreOperation(
            "read_key",
            StoreOperationKind.Read,
            "Reads one live key: its type, size, expiry and a string's value.",
            [
                new StoreArgument("database", StoreArgumentType.Integer, true, "The database, 0 to 15."),
                new StoreArgument("key", StoreArgumentType.Bytes, true, "The key's bytes."),
            ],
            (arguments, writer, _) => RunReadKey(keyspace, arguments, writer)),
        new StoreOperation(
            "list_keys",
            StoreOperationKind.List,
            "Lists live keys matching a KEYS glob in ordinal order of their bytes, one page at a time.",
            [
                new StoreArgument("database", StoreArgumentType.Integer, true, "The database, 0 to 15."),
                new StoreArgument("pattern", StoreArgumentType.Text, true, "The glob; * lists every key."),
                new StoreArgument("after", StoreArgumentType.Bytes, false, "The last key seen; absent starts at the first."),
                new StoreArgument("limit", StoreArgumentType.Integer, false, "The most keys to return, 1 to 1000 (default 100)."),
            ],
            (arguments, writer, _) => RunListKeys(keyspace, arguments, writer)),
    ];

    /// <summary>
    /// Builds the store that resets, snapshots and restores <paramref name="keyspace"/>; the keyspace itself publishes one
    /// <see cref="StoreChange.Reset"/> or <see cref="StoreChange.Restored"/> per run.
    /// </summary>
    /// <param name="keyspace">The keyspace the composed <c>redis</c> and <c>rediss</c> server holds.</param>
    /// <returns>The entry, which describes <see cref="Operations"/>.</returns>
    public static DelegateStoreAdapter For(RedisKeyspace keyspace) =>
        new(
            StoreKind.Keyspace,
            _ =>
            {
                keyspace.Reset();
                return Task.CompletedTask;
            },
            (maxBytes, _) =>
            {
                var snapshot = keyspace.TakeSnapshot(maxBytes);
                return Task.FromResult(new TakenSnapshot(
                    StoreKind.Keyspace,
                    snapshot.ByteCount,
                    _ =>
                    {
                        keyspace.Restore(snapshot);
                        return Task.CompletedTask;
                    }));
            })
        {
            Operations = Operations(keyspace),
            Subject = keyspace,
        };
    /// <summary>Reads one key as <see cref="ComposedStores.ReadKey"/> answers it, for a keyspace that may not be held.</summary>
    /// <param name="keyspace">The keyspace, or <see langword="null"/> when none is held.</param>
    /// <param name="database">The database.</param>
    /// <param name="key">The key's bytes.</param>
    /// <returns>The outcome.</returns>
    public static ComposedReadResult<RedisKeyContents> Read(RedisKeyspace? keyspace, int database, ReadOnlyMemory<byte> key)
    {
        if (database is < 0 or >= 16)
        {
            return ComposedReadResult<RedisKeyContents>.Failed(ComposedReadOutcome.Refused, "The database must be 0 to 15.");
        }

        var read = keyspace?.ReadKey(database, key);
        if (read is null)
        {
            return ComposedReadResult<RedisKeyContents>.Failed(ComposedReadOutcome.NotFound, "No such key.");
        }

        return read.Info.ByteCount > ComposedStores.MaxReadBytes
            ? ComposedReadResult<RedisKeyContents>.Failed(ComposedReadOutcome.TooLarge, $"The value holds {read.Info.ByteCount} bytes, more than the {ComposedStores.MaxReadBytes} a read returns.")
            : ComposedReadResult<RedisKeyContents>.Of(read);
    }

    /// <summary>Lists keys as <see cref="ComposedStores.ListKeys"/> answers it, for a keyspace that may not be held.</summary>
    /// <param name="keyspace">The keyspace, or <see langword="null"/> when none is held.</param>
    /// <param name="database">The database.</param>
    /// <param name="pattern">The glob.</param>
    /// <param name="after">The last key seen.</param>
    /// <param name="limit">The most keys to return.</param>
    /// <returns>The page, or a refusal.</returns>
    public static ComposedReadResult<ComposedKeyPage> List(RedisKeyspace? keyspace, int database, string pattern, ReadOnlyMemory<byte> after, int limit)
    {
        ArgumentNullException.ThrowIfNull(pattern);
        if (limit is < 1 or > 1000 || database is < 0 or >= 16)
        {
            return ComposedReadResult<ComposedKeyPage>.Failed(ComposedReadOutcome.Refused, "The limit must be 1 to 1000 and the database 0 to 15.");
        }

        var page = keyspace?.ListKeys(database, pattern, after, limit);
        return ComposedReadResult<ComposedKeyPage>.Of(page is null ? new([], false) : new(page.Keys, page.HasMore));
    }

    /// <summary>Writes one key as <c>ComposedStores.SeedKeyAsync</c> does, for a keyspace that may not be held.</summary>
    /// <param name="keyspace">The keyspace, or <see langword="null"/> when none is held.</param>
    /// <param name="database">The database.</param>
    /// <param name="key">The key.</param>
    /// <param name="value">The value.</param>
    /// <param name="expiry">How long the key lives, or <see langword="null"/>.</param>
    /// <param name="keepOnReset">Whether a reset writes the key back.</param>
    /// <param name="cancellationToken">Cancels the seed before it starts.</param>
    /// <returns>A task that completes once the key is written.</returns>
    /// <exception cref="InvalidOperationException">No keyspace is held, or the keyspace refuses.</exception>
    public static Task Seed(RedisKeyspace? keyspace, int database, ReadOnlyMemory<byte> key, ReadOnlyMemory<byte> value, TimeSpan? expiry, bool keepOnReset, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var held = keyspace ?? throw new InvalidOperationException("This instance holds no Redis keyspace.");
        held.SeedKey(database, key, value, expiry, keepOnReset);
        return Task.CompletedTask;
    }

    private static Task RunSetKey(RedisKeyspace keyspace, StoreArgumentValues arguments, CancellationToken cancellationToken)
    {
        try
        {
            var expiry = arguments.Integer("expiry_milliseconds") is { } milliseconds ? TimeSpan.FromMilliseconds(milliseconds) : (TimeSpan?)null;
            return Seed(keyspace, DatabaseOf(arguments), arguments.Bytes("key"), arguments.Bytes("value"), expiry, arguments.Flag("keep_on_reset"), cancellationToken);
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

    private static Task RunReadKey(RedisKeyspace keyspace, StoreArgumentValues arguments, IStoreResultWriter writer)
    {
        var read = Read(keyspace, DatabaseOf(arguments), arguments.Bytes("key"));
        if (!read.IsFound)
        {
            throw new StoreOperationRefusedException(read.Reason!);
        }

        WriteKeyInfo(writer, read.Value!.Info);
        if (read.Value.Value is { } value)
        {
            writer.Bytes("value", value);
        }

        return Task.CompletedTask;
    }

    private static Task RunListKeys(RedisKeyspace keyspace, StoreArgumentValues arguments, IStoreResultWriter writer)
    {
        var limit = (int)Math.Clamp(arguments.Integer("limit") ?? DefaultListLimit, -1, 1001);
        var page = List(keyspace, DatabaseOf(arguments), arguments.Text("pattern")!, arguments.Bytes("after"), limit);
        if (!page.IsFound)
        {
            throw new StoreOperationRefusedException(page.Reason!);
        }

        writer.Flag("has_more", page.Value!.HasMore);
        writer.BeginList("keys");
        foreach (var info in page.Value.Keys)
        {
            writer.BeginItem();
            WriteKeyInfo(writer, info);
            writer.EndItem();
        }

        writer.EndList();
        return Task.CompletedTask;
    }

    // A database outside 0 to 15, however far, becomes -1 or 16, which the typed answers refuse alike.
    private static int DatabaseOf(StoreArgumentValues arguments) => (int)Math.Clamp(arguments.Integer("database") ?? 0, -1, 16);

    private static void WriteKeyInfo(IStoreResultWriter writer, RedisKeyInfo info)
    {
        writer.Bytes("key", info.Key);
        writer.Text("type", info.Type);
        writer.Number("byte_count", info.ByteCount);
        writer.Text("expires_at", info.ExpiresAt?.ToString("O", CultureInfo.InvariantCulture));
    }
}
