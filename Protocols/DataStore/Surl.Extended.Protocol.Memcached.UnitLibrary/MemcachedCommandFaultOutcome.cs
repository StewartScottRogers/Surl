namespace Surl.Extended.Protocol.Memcached;

/// <summary>What the fault plan makes of a command about to run.</summary>
/// <param name="IsDropped">Whether a rule dropped the connection, so nothing more is sent.</param>
/// <param name="ReplyLine">The line a rule answers in place of running the command, or <see langword="null"/>.</param>
internal readonly record struct MemcachedCommandFaultOutcome(bool IsDropped, string? ReplyLine);
