namespace Surl.Extended.Protocol.Memcached;

/// <summary>What <c>incr</c> or <c>decr</c> did.</summary>
public enum MemcachedArithmeticKind
{
    /// <summary>The number was changed.</summary>
    Changed,

    /// <summary>There is no item.</summary>
    NotFound,

    /// <summary>The value is not a number.</summary>
    NotNumeric,

    /// <summary>The longer number would pass the bound on bytes held.</summary>
    OutOfMemory,
}
