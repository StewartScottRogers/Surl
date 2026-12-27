using System.Text.Json;
using Surl.Api;

namespace Surl.Mcp;

/// <summary>
/// Reads the memcached item one item of <c>start_server</c>'s <c>memcached_items</c> describes (ADR-0234 decision 11):
/// <c>key</c> or <c>key_base64</c>, <c>value</c> or <c>value_base64</c> (each as <see cref="SeededContent"/> reads it),
/// <c>flags</c> (default 0) and <c>expire_ms</c> (default: never). A key or value the cache does not take is refused.
/// </summary>
internal static class MemcachedItemArguments
{
    private const int LongestKeyByteCount = 250;
    private const int LargestValueByteCount = 1048576;

    /// <summary>Reads the item <paramref name="arguments"/> describe.</summary>
    /// <param name="arguments">The object holding the properties; the schema has checked their types and ranges.</param>
    /// <param name="item">The item, or <see langword="null"/> when refused.</param>
    /// <returns>Why the item is refused, never showing its value, or <see langword="null"/>.</returns>
    public static string? TryRead(JsonElement arguments, out SurlMemcachedSeed? item)
    {
        item = null;
        byte[]? value = null;
        if ((SeededContent.TryRead(arguments, "key", "key_base64", out var key) ?? SeededContent.TryRead(arguments, "value", "value_base64", out value)) is { } refusal)
        {
            return refusal;
        }

        if (key!.Length is 0 or > LongestKeyByteCount || key.AsSpan().IndexOfAny(" \r\n"u8) >= 0)
        {
            return $"{GivenName(arguments, "key", "key_base64")}: a key is 1 to 250 bytes with no space, carriage return or line feed";
        }

        if (value!.Length > LargestValueByteCount)
        {
            return $"{GivenName(arguments, "value", "value_base64")}: a value holds at most 1048576 bytes";
        }

        var flags = arguments.TryGetProperty("flags", out var flagsValue) ? (uint)flagsValue.GetWholeInt64() : 0;
        TimeSpan? expiry = arguments.TryGetProperty("expire_ms", out var expireValue) ? TimeSpan.FromMilliseconds(expireValue.GetWholeInt64()) : null;
        item = new SurlMemcachedSeed(key, value, expiry, flags);
        return null;
    }

    private static string GivenName(JsonElement arguments, string textName, string base64Name) =>
        arguments.TryGetProperty(textName, out _) ? textName : base64Name;
}
