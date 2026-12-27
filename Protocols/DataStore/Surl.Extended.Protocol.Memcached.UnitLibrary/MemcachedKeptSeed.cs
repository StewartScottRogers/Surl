namespace Surl.Extended.Protocol.Memcached;

/// <summary>
/// One item a reset writes back. It holds how long the item lives, not when it expires, so the deadline is
/// measured again from each reset.
/// </summary>
/// <param name="Key">The key.</param>
/// <param name="Value">The value as seeded.</param>
/// <param name="Flags">The number stored with the value.</param>
/// <param name="Lifetime">How long the item lives from a reset, or <see langword="null"/> when it never expires.</param>
internal sealed record MemcachedKeptSeed(ReadOnlyMemory<byte> Key, ReadOnlyMemory<byte> Value, uint Flags, TimeSpan? Lifetime)
{
    /// <summary>The key and value bytes the item holds.</summary>
    public long HeldByteCount => Key.Length + Value.Length;
}
