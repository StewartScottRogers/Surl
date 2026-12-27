using System.Text;

namespace Surl.Api;

/// <summary>One live memcached item as <see cref="SurlServerMemcachedItems"/>.ListAsync lists it: everything but its value.</summary>
/// <param name="KeyBytes">The key's bytes, as a client or a seed wrote them.</param>
/// <param name="Flags">The number stored with the value.</param>
/// <param name="Cas">The number of the change that stored the value, as <c>gets</c> answers it.</param>
/// <param name="ByteCount">The bytes the value holds.</param>
/// <param name="ExpiresAt">When the item expires, or <see langword="null"/> when it never does.</param>
public sealed record SurlMemcachedItemInfo(ReadOnlyMemory<byte> KeyBytes, uint Flags, ulong Cas, long ByteCount, DateTimeOffset? ExpiresAt)
{
    /// <summary>The key read as UTF-8; invalid bytes read as the replacement character, so use <see cref="KeyBytes"/> for exact bytes.</summary>
    public string Key => Encoding.UTF8.GetString(KeyBytes.Span);
}
