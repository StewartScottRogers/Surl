namespace Surl.Protocol.Http;

/// <summary>How joining partial uploads into one body ended (tus concatenation).</summary>
public enum ResumableConcatenationOutcome
{
    /// <summary>Every named upload is a complete partial upload and their bytes were joined in order.</summary>
    Joined,

    /// <summary>A named upload does not exist.</summary>
    Missing,

    /// <summary>A named upload was not created as a partial upload.</summary>
    NotPartial,

    /// <summary>A named partial upload has not yet received all of its bytes.</summary>
    Incomplete,
}
