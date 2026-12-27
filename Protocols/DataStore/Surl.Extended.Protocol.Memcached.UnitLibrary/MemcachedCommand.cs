namespace Surl.Extended.Protocol.Memcached;

/// <summary>
/// One command line that passed its word count, key and number checks. A property the command's
/// <see cref="Verb"/> does not take keeps its default.
/// </summary>
public sealed record MemcachedCommand
{
    /// <summary>Which command.</summary>
    public required MemcachedVerb Verb { get; init; }

    /// <summary>The keys named, each 1 to 250 bytes, in the order sent; one key may be named twice.</summary>
    public IReadOnlyList<byte[]> Keys { get; init; } = [];

    /// <summary>The <c>flags</c> of a storage command.</summary>
    public uint Flags { get; init; }

    /// <summary>The <c>exptime</c> of a storage, <c>touch</c>, <c>gat</c> or <c>gats</c> command, or the delay of <c>flush_all</c>.</summary>
    public int ExpTime { get; init; }

    /// <summary>The length a storage command declares for its data block, the CR LF after it not counted.</summary>
    public int ByteCount { get; init; }

    /// <summary>The <c>cas</c> number a <c>cas</c> command gives.</summary>
    public ulong Unique { get; init; }

    /// <summary>The number <c>incr</c> or <c>decr</c> adds or takes.</summary>
    public ulong Delta { get; init; }

    /// <summary>The words after <c>stats</c>.</summary>
    public IReadOnlyList<byte[]> Arguments { get; init; } = [];

    /// <summary>Whether the client asked for no reply to this command, so nothing at all is answered for it.</summary>
    public bool NoReply { get; init; }

    /// <summary>Whether a data block follows the line.</summary>
    public bool TakesDataBlock => Verb <= MemcachedVerb.Cas;
}
