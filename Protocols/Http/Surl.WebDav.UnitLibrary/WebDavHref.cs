namespace Surl.WebDav;

/// <summary>
/// Writes the <c>D:href</c> of a resource (ADR-0213 decision 4).
/// </summary>
internal static class WebDavHref
{
    /// <summary>
    /// Makes the absolute-path form of a request path: each segment percent-decoded once and encoded again with
    /// only RFC 3986's unreserved characters left as they are, and a collection's href ending in <c>/</c>.
    /// </summary>
    /// <param name="requestPath">A request path the content store has already mapped, so it is validly encoded.</param>
    /// <param name="isCollection">Whether the resource is a folder.</param>
    /// <returns>The href; <c>/</c> for the root.</returns>
    public static string Of(string requestPath, bool isCollection)
    {
        string[] segments = [.. Segments(requestPath).Select(Uri.EscapeDataString)];
        string path = "/" + string.Join('/', segments);
        return isCollection && segments.Length > 0 ? path + "/" : path;
    }

    /// <summary>
    /// The decoded last segment of a request path, which is the resource's <c>displayname</c>; empty for the root.
    /// </summary>
    /// <param name="requestPath">A request path the content store has already mapped.</param>
    /// <returns>The name.</returns>
    public static string LastSegmentOf(string requestPath) => Segments(requestPath).LastOrDefault() ?? string.Empty;

    /// <summary>
    /// The key <see cref="WebDavState"/> holds a resource's dead properties under: its href without a trailing slash.
    /// </summary>
    /// <param name="href">An href <see cref="Of"/> wrote.</param>
    /// <returns>The key; <c>/</c> for the root.</returns>
    public static string KeyOf(string href) => href.Length > 1 ? href.TrimEnd('/') : href;

    private static IEnumerable<string> Segments(string requestPath) =>
        requestPath.Split('/', StringSplitOptions.RemoveEmptyEntries).Select(Uri.UnescapeDataString);
}
