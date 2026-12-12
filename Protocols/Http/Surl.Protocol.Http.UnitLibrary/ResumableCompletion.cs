namespace Surl.Protocol.Http;

/// <summary>How an append says whether it finishes the upload.</summary>
public enum ResumableCompletion
{
    /// <summary>The upload is finished when its staged bytes reach its declared length (tus 1.0).</summary>
    ByLength,

    /// <summary>The request says it finishes the upload: <c>Upload-Complete: ?1</c> of the IETF draft.</summary>
    Complete,

    /// <summary>The request says it does not finish the upload: <c>Upload-Complete: ?0</c> of the IETF draft.</summary>
    Incomplete,
}
