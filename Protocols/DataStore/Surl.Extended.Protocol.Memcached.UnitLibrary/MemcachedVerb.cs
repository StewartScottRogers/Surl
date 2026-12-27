namespace Surl.Extended.Protocol.Memcached;

/// <summary>The command names the text protocol of memcached 1.6.39 gives that are answered (ADR-0234 decision 2).</summary>
public enum MemcachedVerb
{
    /// <summary><c>set</c>: stores a value whatever is under the key.</summary>
    Set,

    /// <summary><c>add</c>: stores a value under an absent key.</summary>
    Add,

    /// <summary><c>replace</c>: stores a value under a present key.</summary>
    Replace,

    /// <summary><c>append</c>: joins bytes after a value.</summary>
    Append,

    /// <summary><c>prepend</c>: joins bytes before a value.</summary>
    Prepend,

    /// <summary><c>cas</c>: stores a value when the item's <c>cas</c> number is the one given.</summary>
    Cas,

    /// <summary><c>get</c>: reads values.</summary>
    Get,

    /// <summary><c>gets</c>: reads values with their <c>cas</c> numbers.</summary>
    Gets,

    /// <summary><c>gat</c>: sets expiries and reads values.</summary>
    Gat,

    /// <summary><c>gats</c>: sets expiries and reads values with their <c>cas</c> numbers.</summary>
    Gats,

    /// <summary><c>delete</c>: removes an item.</summary>
    Delete,

    /// <summary><c>incr</c>: adds to a number.</summary>
    Incr,

    /// <summary><c>decr</c>: takes from a number.</summary>
    Decr,

    /// <summary><c>touch</c>: sets an expiry.</summary>
    Touch,

    /// <summary><c>flush_all</c>: removes every item, now or later.</summary>
    FlushAll,

    /// <summary><c>version</c>: asks the server's version.</summary>
    Version,

    /// <summary><c>verbosity</c>: sets how much the server logs.</summary>
    Verbosity,

    /// <summary><c>stats</c>: asks the server's statistics.</summary>
    Stats,

    /// <summary><c>quit</c>: ends the connection.</summary>
    Quit,
}
