using Surl.Cli;
using Surl.Protocol.Http;

namespace Surl.Composition;

/// <summary>
/// Composes <c>--resumable-uploads</c> and <c>--resumable-upload-lifetime</c> (ADR-0221 decision 2, BL-2726): the one book of
/// resumable uploads in progress that the HTTP and HTTP/3 servers and the <c>uploads</c> store share. It stages in memory only.
/// </summary>
internal static class ResumableUploadsComposition
{
    /// <summary>Makes the instance's book of resumable uploads.</summary>
    /// <param name="commandLine">The command line, read and checked by the parser.</param>
    /// <returns>The book, or <see langword="null"/> when <c>--resumable-uploads</c> was not given.</returns>
    internal static ResumableUploads? Compose(SurlCommandLine commandLine)
    {
        if (!commandLine.ResumableUploads)
        {
            return null;
        }

        var lifetime = commandLine.ResumableUploadLifetimeSeconds is { } seconds
            ? TimeSpan.FromSeconds(seconds)
            : ResumableUploads.DefaultLifetime;

        return new ResumableUploads(lifetime);
    }
}
