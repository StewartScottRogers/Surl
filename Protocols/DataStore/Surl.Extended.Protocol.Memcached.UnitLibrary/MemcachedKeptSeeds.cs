namespace Surl.Extended.Protocol.Memcached;

/// <summary>
/// The items a reset writes back (ADR-0234 decision 11): one for each key, in the order each was first
/// kept, held apart from the cache so no command changes them. Callers hold the item lock.
/// </summary>
internal sealed class MemcachedKeptSeeds
{
    private readonly OrderedDictionary<string, MemcachedKeptSeed> seeds = new(StringComparer.Ordinal);
    private long byteCount;

    /// <summary>The kept items, in the order each was first kept.</summary>
    public IEnumerable<KeyValuePair<string, MemcachedKeptSeed>> InOrderFirstKept => seeds;

    /// <summary>
    /// Whether keeping <paramref name="seed"/> under <paramref name="name"/> would pass a bound, so that a
    /// reset could not write every kept item back.
    /// </summary>
    public bool WouldPass(string name, MemcachedKeptSeed seed, int itemBound, long byteBound)
    {
        var older = seeds.GetValueOrDefault(name);
        return (older is null && seeds.Count >= itemBound)
            || byteCount - (older?.HeldByteCount ?? 0) + seed.HeldByteCount > byteBound;
    }

    /// <summary>Keeps <paramref name="seed"/>, replacing an earlier one of the same key.</summary>
    public void Keep(string name, MemcachedKeptSeed seed)
    {
        byteCount += seed.HeldByteCount - (seeds.GetValueOrDefault(name)?.HeldByteCount ?? 0);
        seeds[name] = seed;
    }
}
