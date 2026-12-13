namespace Surl.Protocol.Http;

/// <summary>How setting the length of a resumable upload that was created with a deferred length ended (tus creation-defer-length).</summary>
public enum ResumableLengthOutcome
{
    /// <summary>The length is now the one asked for (it already was, or it was not yet known).</summary>
    Set,

    /// <summary>There is no such upload.</summary>
    Missing,

    /// <summary>The upload already has another length; a length, once set, is not changed.</summary>
    Conflicts,

    /// <summary>The length asked for is less than the bytes already staged.</summary>
    BelowOffset,
}
