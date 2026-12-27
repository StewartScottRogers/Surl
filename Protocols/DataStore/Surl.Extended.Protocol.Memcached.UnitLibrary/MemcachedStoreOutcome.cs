namespace Surl.Extended.Protocol.Memcached;

/// <summary>What a storage command did.</summary>
public enum MemcachedStoreOutcome
{
    /// <summary>The value was stored.</summary>
    Stored,

    /// <summary>The command's condition was not met, or a joined value passes a limit.</summary>
    NotStored,

    /// <summary><c>cas</c>: the item's number is another one.</summary>
    Exists,

    /// <summary><c>cas</c>: there is no item.</summary>
    NotFound,

    /// <summary>The value passes <see cref="MemcachedItems.MaxValueByteCount"/>.</summary>
    ValueTooLarge,

    /// <summary>The value would pass the bound on items or bytes held.</summary>
    OutOfMemory,
}
