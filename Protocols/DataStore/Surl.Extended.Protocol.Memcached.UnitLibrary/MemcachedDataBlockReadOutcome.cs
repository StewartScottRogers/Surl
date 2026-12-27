namespace Surl.Extended.Protocol.Memcached;

/// <summary>One result of <see cref="MemcachedCommandReader.ReadDataBlockAsync"/>.</summary>
/// <param name="Kind">What was found.</param>
/// <param name="Value">For <see cref="MemcachedDataBlockReadKind.Data"/>, the declared bytes; otherwise empty.</param>
public readonly record struct MemcachedDataBlockReadOutcome(MemcachedDataBlockReadKind Kind, ReadOnlyMemory<byte> Value);
