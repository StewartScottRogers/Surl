using Surl.Cli;
using Surl.Output;
using Surl.WebDav;

namespace Surl.Composition;

/// <summary>
/// Composes <c>--webdav</c> (ADR-0213 decision 3): the one WebDAV answerer over the shared content store, which the HTTP/1.x,
/// HTTP/2 and HTTP/3 servers share, and the start warning for listing folders although <c>--list-directories</c> is not given.
/// </summary>
internal static class WebDavComposition
{
    /// <summary>The line written on a start that gives <c>--webdav</c> without <c>--list-directories</c> (ADR-0213 decision 3).</summary>
    internal const string ListingWarning =
        "surl: warning: --webdav lists folders to PROPFIND although --list-directories is not given";

    /// <summary>Makes the answerer over the content store.</summary>
    /// <param name="commandLine">The command line, read and checked by the parser.</param>
    /// <param name="contentStore">The one content store FTP, SFTP, SMB and HTTP share.</param>
    /// <returns>The answerer, or <see langword="null"/> when <c>--webdav</c> was not given.</returns>
    internal static PropfindAnswerer? Compose(SurlCommandLine commandLine, Surl.Content.ContentStore contentStore) =>
        commandLine.WebDav ? new PropfindAnswerer(contentStore) : null;

    /// <summary>Writes the listing warning, from the info level up, when <c>--webdav</c> is given without <c>--list-directories</c>.</summary>
    /// <param name="commandLine">The command line.</param>
    /// <param name="log">Where the start-up warnings go.</param>
    internal static void WriteLooseningWarning(SurlCommandLine commandLine, TextWriter log)
    {
        if (commandLine.LogLevel < LogLevel.Info || !commandLine.WebDav || commandLine.ListDirectories)
        {
            return;
        }

        log.WriteLine(ListingWarning);
    }
}
