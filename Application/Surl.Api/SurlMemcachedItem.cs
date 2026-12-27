using System.Text;

namespace Surl.Api;

/// <summary>One live memcached item read back by <see cref="SurlServerMemcachedItems"/>.GetAsync.</summary>
/// <param name="Info">The item's key, flags, <c>cas</c> number, size and expiry.</param>
/// <param name="Value">A copy of the value's bytes.</param>
public sealed record SurlMemcachedItem(SurlMemcachedItemInfo Info, ReadOnlyMemory<byte> Value)
{
    /// <summary>The value read as UTF-8; invalid bytes read as the replacement character, so use <see cref="Value"/> for exact bytes.</summary>
    public string Text => Encoding.UTF8.GetString(Value.Span);
}
