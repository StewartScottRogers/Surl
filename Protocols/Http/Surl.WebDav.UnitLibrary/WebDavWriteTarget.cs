using Surl.Content;

namespace Surl.WebDav;

/// <summary>
/// Maps the request path of a write (<c>MKCOL</c> or <c>DELETE</c>) through the content store and names the answer for a
/// path it cannot serve (ADR-0213 decision 3: confinement).
/// </summary>
internal static class WebDavWriteTarget
{
    /// <summary>The longest request path a write takes, in characters; one more is <c>414</c>.</summary>
    public const int MaxRequestPathLength = 2048;

    /// <summary>
    /// Maps the request path, or answers for a path that cannot be mapped.
    /// </summary>
    /// <remarks>
    /// An overlong path is <c>414</c>. A path whose percent-encoding, UTF-8 or control characters are malformed is
    /// <c>400</c>. Any other refusal - a <c>..</c> segment (encoded or not), a separator or colon in a segment, a
    /// device name, a path that resolves outside the root - is <c>403</c>, as <c>PUT</c> answers it.
    /// </remarks>
    /// <param name="store">The content store.</param>
    /// <param name="request">The request.</param>
    /// <param name="mapping">The mapping when the answer is <see langword="null"/>; otherwise unusable.</param>
    /// <returns>The answer for a path that cannot be used, or <see langword="null"/> when <paramref name="mapping"/> is mapped.</returns>
    public static WebDavAnswer? RefusalOf(ContentStore store, WebDavRequest request, out ContentPathMapping mapping)
    {
        if (request.RequestPath.Length > MaxRequestPathLength)
        {
            mapping = store.MapRequestPathForCaller("/", request.Caller);
            return Plain(414);
        }

        mapping = store.MapRequestPathForCaller(request.RequestPath, request.Caller);
        return mapping.Refusal switch
        {
            ContentPathRefusal.None => null,
            ContentPathRefusal.InvalidPercentEncoding or ContentPathRefusal.InvalidUtf8 or ContentPathRefusal.ControlCharacter => Plain(400),
            _ => Plain(403),
        };
    }

    /// <summary>
    /// The mapping a <c>DELETE</c> or <c>MOVE</c> acts on: a peer-made link named with a trailing <c>/</c> is the link itself,
    /// not the folder it names (ADR-0242 decision 8).
    /// </summary>
    /// <param name="store">The content store.</param>
    /// <param name="request">The request.</param>
    /// <param name="mapping">The mapping of the request path as sent, which is mapped.</param>
    /// <returns>The mapping of the path without its trailing <c>/</c> when a link is there, else <paramref name="mapping"/>.</returns>
    public static ContentPathMapping OfLinkItselfOr(ContentStore store, WebDavRequest request, ContentPathMapping mapping)
    {
        ContentPathMapping unslashed = store.MapRequestPathForCaller(request.RequestPath.TrimEnd('/'), request.Caller);
        return unslashed.IsMapped && store.GetPeerLinkStatus(unslashed) is not null ? unslashed : mapping;
    }

    /// <summary><c>423 Locked</c> with the <c>lock-token-submitted</c> precondition naming the locked resource (RFC 4918, section 16).</summary>
    /// <param name="lockedKey">The key of the locked resource.</param>
    /// <returns>The answer.</returns>
    public static WebDavAnswer Locked(string lockedKey) =>
        Xml(423, MultistatusWriter.WriteError(new System.Xml.Linq.XElement(WebDavNames.LockTokenSubmitted, new System.Xml.Linq.XElement(WebDavNames.Href, lockedKey))));

    /// <summary>
    /// <c>207 Multi-Status</c> naming resources that stood in the way, each with its status line (RFC 4918, sections 9.6.1 and 9.10.3).
    /// </summary>
    /// <param name="statusLineByHref">Each resource's href and the status line it is named with, in order.</param>
    /// <returns>The answer.</returns>
    public static WebDavAnswer MultistatusOf(IEnumerable<KeyValuePair<string, string>> statusLineByHref) =>
        Xml(
            207,
            MultistatusWriter.Write(statusLineByHref.Select(named => new System.Xml.Linq.XElement(
                WebDavNames.Response,
                new System.Xml.Linq.XElement(WebDavNames.Href, named.Key),
                new System.Xml.Linq.XElement(WebDavNames.Status, named.Value)))));

    /// <summary>The strong entity tag <c>GET</c> answers for a file.</summary>
    /// <param name="status">What the store says of the resource.</param>
    /// <returns>The tag with its quotes; <see langword="null"/> for a folder.</returns>
    public static string? ETagOf(ContentEntryStatus status) =>
        status.Kind == ContentEntryKind.File ? new ContentFileStatus(status.Length ?? 0, status.LastModifiedUtc).StrongETag() : null;

    /// <summary>A plain error: no field and no body, so the HTTP server writes its own error text.</summary>
    /// <param name="statusCode">The status code.</param>
    /// <returns>The answer.</returns>
    public static WebDavAnswer Plain(int statusCode) => new(statusCode, [], []);

    /// <summary>An XML answer: its <c>Content-Type</c> and exact <c>Content-Length</c>.</summary>
    /// <param name="statusCode">The status code.</param>
    /// <param name="body">The XML bytes.</param>
    /// <returns>The answer.</returns>
    public static WebDavAnswer Xml(int statusCode, byte[] body) =>
        new(
            statusCode,
            [
                new("Content-Type", "application/xml; charset=utf-8"),
                new("Content-Length", body.Length.ToString(System.Globalization.CultureInfo.InvariantCulture)),
            ],
            body);

    /// <summary>A success with no body: <c>Content-Length: 0</c> and nothing else.</summary>
    /// <param name="statusCode">The status code.</param>
    /// <returns>The answer.</returns>
    public static WebDavAnswer Empty(int statusCode) => new(statusCode, [new("Content-Length", "0")], []);
}
