namespace Surl.WebDav;

/// <summary>What became of a request to release a lock.</summary>
public enum WebDavUnlock
{
    /// <summary>The lock was released.</summary>
    Released,

    /// <summary>No live lock on or reaching the resource has the token.</summary>
    NoSuchLock,

    /// <summary>The lock belongs to another account.</summary>
    NotYours,
}
