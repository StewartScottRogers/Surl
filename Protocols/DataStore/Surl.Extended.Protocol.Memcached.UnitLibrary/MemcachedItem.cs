namespace Surl.Extended.Protocol.Memcached;

/// <summary>One cached item as it is at one moment; a change makes a new one.</summary>
/// <param name="Key">The key.</param>
/// <param name="Value">The value.</param>
/// <param name="Flags">The number the client stored with the value.</param>
/// <param name="Cas">The number of the change that stored the value.</param>
/// <param name="ExpiresAt">The instant from which the item is absent, or <see langword="null"/> when it never is.</param>
public sealed record MemcachedItem(
    ReadOnlyMemory<byte> Key, ReadOnlyMemory<byte> Value, uint Flags, ulong Cas, DateTimeOffset? ExpiresAt)
{
    internal long HeldByteCount => Key.Length + Value.Length;

    internal bool IsExpiredAt(DateTimeOffset now) => now >= ExpiresAt;
}
