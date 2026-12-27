namespace Surl.Extended.Protocol.Memcached;

/// <summary>One result of <see cref="MemcachedCommandReader.ReadLineAsync"/>.</summary>
/// <param name="Kind">What was found.</param>
/// <param name="Line">For <see cref="MemcachedLineReadKind.Line"/>, the line without its LF and one CR before it; otherwise empty.</param>
public readonly record struct MemcachedLineReadOutcome(MemcachedLineReadKind Kind, ReadOnlyMemory<byte> Line);
