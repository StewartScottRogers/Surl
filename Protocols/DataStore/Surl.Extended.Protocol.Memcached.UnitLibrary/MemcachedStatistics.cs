using System.Globalization;

namespace Surl.Extended.Protocol.Memcached;

/// <summary>
/// The counts one server's <c>stats</c> reports (ADR-0234 decision 7), shared by its connections.
/// </summary>
internal sealed class MemcachedStatistics(MemcachedItems items, TimeProvider timeProvider)
{
    private readonly long startTimestamp = timeProvider.GetTimestamp();
    private long currentConnections;
    private long totalConnections;
    private long getKeys;
    private long storageCommands;
    private long hits;
    private long misses;
    private long storedItemsAtReset;

    /// <summary>Counts a connection being served.</summary>
    public void ConnectionOpened()
    {
        Interlocked.Increment(ref currentConnections);
        Interlocked.Increment(ref totalConnections);
    }

    /// <summary>Counts a connection no longer served.</summary>
    public void ConnectionClosed() => Interlocked.Decrement(ref currentConnections);

    /// <summary>Counts a storage command whose data block was read.</summary>
    public void CountStorageCommand() => Interlocked.Increment(ref storageCommands);

    /// <summary>Counts one key <c>get</c> or <c>gets</c> looked up.</summary>
    public void CountLookup(bool found)
    {
        Interlocked.Increment(ref getKeys);
        Interlocked.Increment(ref found ? ref hits : ref misses);
    }

    /// <summary><c>stats reset</c>: the running totals start again from 0.</summary>
    public void Reset()
    {
        Interlocked.Exchange(ref totalConnections, 0);
        Interlocked.Exchange(ref getKeys, 0);
        Interlocked.Exchange(ref storageCommands, 0);
        Interlocked.Exchange(ref hits, 0);
        Interlocked.Exchange(ref misses, 0);
        Interlocked.Exchange(ref storedItemsAtReset, items.StoredItemCount);
    }

    /// <summary>
    /// The <c>STAT</c> lines and <c>END</c>, each ended by CR LF. Counting the items removes the expired ones,
    /// published as removals that <paramref name="exchangeId"/> observed.
    /// </summary>
    public string Report(long exchangeId)
    {
        var (itemCount, byteCount) = items.RemoveExpiredAndCount(exchangeId);
        // pid is 1 always: a peer is not told the process ID (ADR-0006 section 3).
        (string Name, object Value)[] lines =
        [
            ("pid", 1),
            ("uptime", (long)timeProvider.GetElapsedTime(startTimestamp).TotalSeconds),
            ("time", timeProvider.GetUtcNow().ToUnixTimeSeconds()),
            ("version", MemcachedReplyLines.ReportedVersion),
            ("curr_connections", Interlocked.Read(ref currentConnections)),
            ("total_connections", Interlocked.Read(ref totalConnections)),
            ("cmd_get", Interlocked.Read(ref getKeys)),
            ("cmd_set", Interlocked.Read(ref storageCommands)),
            ("get_hits", Interlocked.Read(ref hits)),
            ("get_misses", Interlocked.Read(ref misses)),
            ("curr_items", itemCount),
            ("total_items", items.StoredItemCount - Interlocked.Read(ref storedItemsAtReset)),
            ("bytes", byteCount),
            ("limit_maxbytes", MemcachedItems.MaxByteCount),
        ];

        return string.Concat(lines.Select(line => string.Create(CultureInfo.InvariantCulture, $"STAT {line.Name} {line.Value}\r\n"))) + "END\r\n";
    }
}
