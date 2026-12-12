namespace Surl.WebDav;

/// <summary>What happened to a resource's dead properties or locks (ADR-0213 decision 6).</summary>
public enum WebDavChangeKind
{
    /// <summary>A property or lock was set, refreshed, copied or moved to the resource.</summary>
    Written,

    /// <summary>A property or lock was removed, expired or moved away from the resource.</summary>
    Deleted,

    /// <summary>A property was set by a store operation that seeds, not by a WebDAV request.</summary>
    Seeded,
}
