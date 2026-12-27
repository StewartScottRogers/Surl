namespace Surl.Extended.Protocol.Memcached;

/// <summary>
/// An opaque copy of one <see cref="MemcachedItems"/> cache's live items (ADR-0234 decision 11): each with
/// its value, flags, <c>cas</c> number and expiry as an absolute deadline. Made by
/// <see cref="MemcachedItems.TakeSnapshot(long)"/> and given back by
/// <see cref="MemcachedItems.Restore(MemcachedSnapshot)"/> to the cache that made it, and to no other.
/// </summary>
public sealed class MemcachedSnapshot
{
    internal MemcachedSnapshot(
        MemcachedItems source, long byteCount, IReadOnlyList<KeyValuePair<string, MemcachedItem>> entries)
    {
        Source = source;
        ByteCount = byteCount;
        Entries = entries;
    }

    /// <summary>The key and value bytes the snapshot holds.</summary>
    public long ByteCount { get; }

    /// <summary>The cache that made it, the only one that restores it.</summary>
    internal MemcachedItems Source { get; }

    internal IReadOnlyList<KeyValuePair<string, MemcachedItem>> Entries { get; }
}
