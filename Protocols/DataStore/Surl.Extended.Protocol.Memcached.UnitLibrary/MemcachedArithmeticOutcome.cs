namespace Surl.Extended.Protocol.Memcached;

/// <summary>The result of <c>incr</c> or <c>decr</c>.</summary>
/// <param name="Kind">What happened.</param>
/// <param name="Number">For <see cref="MemcachedArithmeticKind.Changed"/>, the new number; otherwise 0.</param>
public readonly record struct MemcachedArithmeticOutcome(MemcachedArithmeticKind Kind, ulong Number = 0);
