using System.Globalization;
using Surl.Content;
using Surl.HttpMessage;
using Surl.HttpServing;

namespace Surl.Protocol.Http;

/// <summary>
/// A <c>GET</c> or <c>HEAD</c> of a directory under <c>--list-directories</c> (ADR-0006,
/// amendment 8): named with its trailing slash it is answered <c>200</c> with
/// <see cref="HttpDirectoryIndex"/>, without it <c>301</c> to the name with the slash, so the
/// index's relative links resolve. Without the option a directory is the <c>404</c> a missing
/// path gets.
/// </summary>
internal sealed partial class HttpRequestAnswerer
{
    private static readonly HttpStatus MovedPermanently = new(301, "Moved Permanently");

    // Only the request's own path: a directory a --vary rule chose is not one the client named,
    // so it has no address to redirect to or to resolve links against.
    private bool NamesAListedDirectory(HttpRequest request, string servedPath, ContentPathMapping mapping) =>
        contentStore.ExposureOptions.ListDirectories
        && mapping.EntryKind == ContentEntryKind.Directory
        && servedPath == RequestPath(request.Target);

    private HttpAnswer DirectoryAnswer(HttpRequest request, ContentPathMapping mapping, IReadOnlyList<string> challenges, CancellationToken cancellationToken)
    {
        var path = RequestPath(request.Target);
        if (!path.EndsWith('/'))
        {
            return RedirectToDirectory(request, path, challenges);
        }

        var listing = TryListDirectory(mapping, cancellationToken);
        if (listing is not { IsListed: true })
        {
            context.Log.Note($"{request.Method} {request.Target}: 404, {mapping.Location} could not be listed");

            return NonRefusalErrorAnswer(request, HttpStatus.NotFound, challenges);
        }

        var index = HttpDirectoryIndex.Of(listing.Entries);
        context.Log.Note($"{request.Method} {request.Target}: 200, the index of {mapping.Location}");
        HttpAnswerBody body = request.Method == "GET" ? new HttpAnswerBody.Bytes(index) : HttpAnswerBody.None;

        return new HttpAnswer(HttpStatus.Ok, DirectoryAnswerFields([new("Content-Type", HttpDirectoryIndex.ContentType)], index.Length, challenges), body, IsRefusal: false, LeavesRequestBodyUnread: request.Body.IsAnnounced);
    }

    // The Location is relative, the last segment and a slash, so it can never name another
    // authority; the segment is untrusted, so it is decoded and encoded again, which leaves no
    // character a field or a URL reference would read as anything but part of the name.
    private HttpAnswer RedirectToDirectory(HttpRequest request, string path, IReadOnlyList<string> challenges)
    {
        var location = Uri.EscapeDataString(Uri.UnescapeDataString(path[(path.LastIndexOf('/') + 1)..])) + "/";
        context.Log.Note($"{request.Method} {request.Target}: 301, a directory, redirected to {location}");

        return new HttpAnswer(MovedPermanently, DirectoryAnswerFields([new("Location", location)], 0, challenges), HttpAnswerBody.None, IsRefusal: false, LeavesRequestBodyUnread: request.Body.IsAnnounced);
    }

    // A directory that cannot be read is answered as one that does not exist, as a file is (ADR-0023).
    private ContentDirectoryListing? TryListDirectory(ContentPathMapping mapping, CancellationToken cancellationToken)
    {
        try
        {
            return contentStore.ListDirectory(mapping, cancellationToken);
        }
        catch (Exception failure) when (failure is IOException or UnauthorizedAccessException)
        {
            context.Log.Note($"{mapping.Location} could not be listed ({failure.GetType().Name}: {failure.Message})");

            return null;
        }
    }

    // Date, Server, the answer's own field, Content-Length, then the challenges.
    private List<KeyValuePair<string, string>> DirectoryAnswerFields(IReadOnlyList<KeyValuePair<string, string>> ownFields, int contentLength, IReadOnlyList<string> challenges)
    {
        List<KeyValuePair<string, string>> fields =
        [
            new("Date", FormatHttpDate(Now())),
            new("Server", HttpResponseHead.ServerName),
            .. ownFields,
            new("Content-Length", contentLength.ToString(CultureInfo.InvariantCulture)),
        ];

        return AddChallenges(fields, challenges);
    }
}
