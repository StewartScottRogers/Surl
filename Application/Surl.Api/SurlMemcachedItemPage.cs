namespace Surl.Api;

/// <summary>A page of live memcached items in ordinal order of their key bytes.</summary>
/// <param name="Items">At most the limit asked for, each after the key the listing started from.</param>
/// <param name="HasMore">Whether matching items beyond these remain.</param>
public sealed record SurlMemcachedItemPage(IReadOnlyList<SurlMemcachedItemInfo> Items, bool HasMore);
