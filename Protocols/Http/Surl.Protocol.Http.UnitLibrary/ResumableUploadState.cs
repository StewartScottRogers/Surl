namespace Surl.Protocol.Http;

/// <summary>One resumable upload as it stood when it was read.</summary>
/// <param name="Id">The upload's id: 32 lower-case hex characters.</param>
/// <param name="DestinationPath">The request path the finished file is stored at.</param>
/// <param name="Length">The declared length.</param>
/// <param name="Offset">The bytes staged so far.</param>
/// <param name="Metadata">The tus <c>Upload-Metadata</c> value as sent, or <see langword="null"/>.</param>
/// <param name="ExpiresAt">The instant the upload expires if nothing touches it.</param>
/// <param name="Protocol">Which protocol made the upload: <see cref="ResumableUploadState.TusProtocol"/> or <see cref="ResumableUploadState.DraftProtocol"/>.</param>
/// <param name="IsPartial">Whether it is a tus partial upload (concatenation): its bytes are kept to be joined and it is never stored as a file itself.</param>
public sealed record ResumableUploadState(string Id, string DestinationPath, long Length, long Offset, string? Metadata, DateTimeOffset ExpiresAt, string Protocol = ResumableUploadState.TusProtocol, bool IsPartial = false)
{
    /// <summary>The path of the segment every upload url starts with.</summary>
    public const string UrlPrefix = "/.surl-uploads/";

    /// <summary>The protocol name of a tus 1.0 upload.</summary>
    public const string TusProtocol = "tus";

    /// <summary>The protocol name of an upload of the IETF resumable-upload draft.</summary>
    public const string DraftProtocol = "draft";

    /// <summary>The <see cref="Length"/> of an upload whose final size is not known (a draft upload created without <c>Upload-Length</c>).</summary>
    public const long UnknownLength = -1;

    /// <summary>The upload's url, an origin-relative path.</summary>
    public string Url => UrlPrefix + Id;
}
