namespace Surl.Protocol.Http;

/// <summary>One resumable upload as it stood when it was read.</summary>
/// <param name="Id">The upload's id: 32 lower-case hex characters.</param>
/// <param name="DestinationPath">The request path the finished file is stored at.</param>
/// <param name="Length">The declared length.</param>
/// <param name="Offset">The bytes staged so far.</param>
/// <param name="Metadata">The tus <c>Upload-Metadata</c> value as sent, or <see langword="null"/>.</param>
/// <param name="ExpiresAt">The instant the upload expires if nothing touches it.</param>
public sealed record ResumableUploadState(string Id, string DestinationPath, long Length, long Offset, string? Metadata, DateTimeOffset ExpiresAt)
{
    /// <summary>The path of the segment every upload url starts with.</summary>
    public const string UrlPrefix = "/.surl-uploads/";

    /// <summary>The upload's url, an origin-relative path.</summary>
    public string Url => UrlPrefix + Id;
}
