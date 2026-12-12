namespace Surl.Protocol.Http;

/// <summary>How an append to a resumable upload ended.</summary>
public enum ResumableAppendOutcome
{
    /// <summary>The bytes were staged and the upload is not yet whole.</summary>
    Appended,

    /// <summary>The bytes were staged, the upload reached its length and left the book.</summary>
    Completed,

    /// <summary>There is no such upload.</summary>
    Missing,

    /// <summary>The upload is not at the offset the client named; nothing changed.</summary>
    OffsetMismatch,

    /// <summary>The bytes would go past the declared length; nothing changed.</summary>
    PastLength,

    /// <summary>The staging limit leaves no room for the bytes; nothing changed.</summary>
    NoRoom,

    /// <summary>The request's completion claim disagrees with the declared length; nothing changed.</summary>
    LengthMismatch,
}
