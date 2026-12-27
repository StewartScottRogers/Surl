namespace Surl.Extended.Protocol.Memcached;

/// <summary>One live item as a listing gives it (ADR-0234 decision 11): everything but its value.</summary>
/// <param name="Key">The key.</param>
/// <param name="Flags">The number the client stored with the value.</param>
/// <param name="Cas">The number of the change that stored the value.</param>
/// <param name="ByteCount">The bytes the value holds.</param>
/// <param name="ExpiresAt">The instant from which the item is absent, or <see langword="null"/> when it never is.</param>
public sealed record MemcachedItemInfo(ReadOnlyMemory<byte> Key, uint Flags, ulong Cas, long ByteCount, DateTimeOffset? ExpiresAt);
