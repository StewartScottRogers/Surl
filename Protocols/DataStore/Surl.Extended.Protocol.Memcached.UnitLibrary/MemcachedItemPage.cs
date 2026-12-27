namespace Surl.Extended.Protocol.Memcached;

/// <summary>A page of live items in ordinal order of their key bytes.</summary>
/// <param name="Items">At most the limit asked for, each after the cursor.</param>
/// <param name="HasMore">Whether matching items beyond these remain.</param>
public sealed record MemcachedItemPage(IReadOnlyList<MemcachedItemInfo> Items, bool HasMore);
