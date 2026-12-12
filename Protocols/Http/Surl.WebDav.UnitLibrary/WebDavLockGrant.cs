namespace Surl.WebDav;

/// <summary>What became of a request for a new lock.</summary>
public enum WebDavLockGrant
{
    /// <summary>The lock was made.</summary>
    Granted,

    /// <summary>It conflicts with a lock held.</summary>
    Conflict,

    /// <summary>The table holds <see cref="WebDavLockTable.MaxLocks"/> locks already.</summary>
    TooMany,
}
