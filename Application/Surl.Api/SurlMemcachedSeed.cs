using System.Text;

namespace Surl.Api;

/// <summary>
/// An item the server's memcached cache holds before any listener binds, held in
/// <see cref="SurlServerOptions.MemcachedItems"/>. A reset returns the cache to it (ADR-0234 decision 11). A start
/// checks it: a key that is not 1 to 250 bytes with no space, carriage return or line feed, a value over 1048576 bytes
/// or an expiry outside 1 millisecond to 365 days is an <see cref="ArgumentException"/>.
/// </summary>
/// <param name="Key">The key, 1 to 250 bytes with no space, carriage return or line feed.</param>
/// <param name="Value">The value, which may be empty; at most 1048576 bytes.</param>
/// <param name="Expiry">
/// How long the item lives on <see cref="SurlServerOptions.TimeProvider"/>, measured from the start and again from each
/// reset, 1 millisecond to 365 days, or <see langword="null"/>, the default, for no expiry.
/// </param>
/// <param name="Flags">The number a client reads with the value, 0 by default.</param>
public sealed record SurlMemcachedSeed(ReadOnlyMemory<byte> Key, ReadOnlyMemory<byte> Value, TimeSpan? Expiry = null, uint Flags = 0)
{
    /// <summary>A key and a value written as UTF-8.</summary>
    /// <param name="key">The key, at least one character.</param>
    /// <param name="value">The value, which may be empty.</param>
    /// <param name="expiry">How long the item lives, or <see langword="null"/>, the default, for no expiry.</param>
    /// <param name="flags">The number a client reads with the value, 0 by default.</param>
    /// <exception cref="ArgumentNullException"><paramref name="key"/> or <paramref name="value"/> is null.</exception>
    public SurlMemcachedSeed(string key, string value, TimeSpan? expiry = null, uint flags = 0)
        : this(Utf8BytesOf(key, nameof(key)), Utf8BytesOf(value, nameof(value)), expiry, flags)
    {
    }

    private static byte[] Utf8BytesOf(string text, string parameterName)
    {
        ArgumentNullException.ThrowIfNull(text, parameterName);
        return Encoding.UTF8.GetBytes(text);
    }
}
