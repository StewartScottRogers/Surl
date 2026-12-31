using System.Globalization;
using System.Xml.Linq;
using Surl.Content;

namespace Surl.WebDav;

/// <summary>
/// Answers a <c>PROPFIND</c> of a served path with the <c>207 Multi-Status</c> of RFC 4918 section 9.1 (ADR-0213
/// decision 4), from the content store's view of the path.
/// </summary>
/// <remarks>
/// <c>Depth: 0</c> lists the resource alone and <c>Depth: 1</c> a folder and each direct member, in ordinal order of
/// name. <c>infinity</c>, or no <c>Depth</c> field, is <c>403</c> with the <c>propfind-finite-depth</c> precondition:
/// no tree is ever walked. A path that maps to nothing, or that the share refuses, is <c>404</c>; a body that is not
/// a <c>propfind</c> is <c>400</c>; one over 1 MiB is <c>413</c>; a folder of more than 10,000 members is <c>507</c>.
/// A plain error has no body or field: the HTTP server writes its own error text. Nothing here throws for what a peer
/// sent and no answer carries exception text.
/// </remarks>
/// <param name="store">The content store the path is read from.</param>
/// <param name="state">The dead properties, listed after the live ones; none are listed when <see langword="null"/>.</param>
public sealed class PropfindAnswerer(ContentStore store, WebDavState? state = null)
{
    /// <summary>The most members one answer lists (ADR-0213 decision 4).</summary>
    public const int MaxMembers = 10_000;

    private const string MultistatusContentType = "application/xml; charset=utf-8";

    private readonly ContentStore store = store ?? throw new ArgumentNullException(nameof(store));

    /// <summary>
    /// Answers a <c>PROPFIND</c>.
    /// </summary>
    /// <param name="request">The path, <c>Depth</c> field, body and caller.</param>
    /// <param name="cancellationToken">Checked while a folder is listed.</param>
    /// <returns>The answer.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="request"/> is null.</exception>
    public WebDavAnswer Answer(WebDavRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        WebDavDepth depth = WebDavDepthField.Read(request.DepthField);
        if (depth == WebDavDepth.Infinity)
        {
            return Xml(403, MultistatusWriter.WriteFiniteDepthPrecondition());
        }

        if (request.Body.Length > PropfindBodyReader.MaxBodyBytes)
        {
            return Plain(413);
        }

        return depth == WebDavDepth.Invalid || PropfindBodyReader.Read(request.Body) is not { } query
            ? Plain(400)
            : AnswerFor(request, depth, query, cancellationToken);
    }

    private WebDavAnswer AnswerFor(WebDavRequest request, WebDavDepth depth, PropfindQuery query, CancellationToken cancellationToken)
    {
        ContentPathMapping mapping = store.MapRequestPathForCaller(request.RequestPath, request.Caller);
        ContentEntryStatus? status = mapping.IsMapped ? store.GetEntryStatus(mapping) : null;
        if (status is null)
        {
            return Plain(404);
        }

        bool isCollection = status.Kind == ContentEntryKind.Directory;
        var self = WithState(
            new WebDavResource(
                WebDavHref.Of(request.RequestPath, isCollection),
                WebDavHref.LastSegmentOf(request.RequestPath),
                isCollection,
                status.Length ?? 0,
                status.LastModifiedUtc),
            request.Caller);
        List<WebDavResource> resources = [self];
        if (isCollection && depth == WebDavDepth.One)
        {
            IReadOnlyList<ContentDirectoryEntry> members = store.ListDirectoryWhateverTheListingSwitchSays(mapping, cancellationToken).Entries;
            if (members.Count > MaxMembers)
            {
                return Plain(507);
            }

            resources.AddRange(members.Select(member => MemberOf(self, member, request.Caller)));
        }

        byte[] body = MultistatusWriter.Write(resources.Select(resource => PropfindResponseBuilder.Build(resource, query)));
        return Xml(207, body);
    }

    private WebDavResource MemberOf(WebDavResource folder, ContentDirectoryEntry member, ContentCaller caller)
    {
        bool isCollection = member.Kind == ContentEntryKind.Directory;
        string href = folder.Href + Uri.EscapeDataString(member.Name) + (isCollection ? "/" : string.Empty);
        return WithState(new WebDavResource(href, member.Name, isCollection, member.Length ?? 0, member.LastModifiedUtc), caller);
    }

    // The dead properties and locks of what the href reaches, through any peer-made link.
    private WebDavResource WithState(WebDavResource resource, ContentCaller caller)
    {
        if (state is null)
        {
            return resource;
        }

        WebDavPlace place = WebDavPlace.Of(store, resource.Href, caller);
        return resource with
        {
            DeadProperties = state.PropertiesOf(place.ResourceKey),
            LockDiscovery = WebDavLockXml.LockDiscovery(place.LocksShown(state.Locks), state.Locks.Now),
        };
    }
    private static WebDavAnswer Plain(int statusCode) => new(statusCode, [], []);

    private static WebDavAnswer Xml(int statusCode, byte[] body) =>
        new(
            statusCode,
            [
                new("Content-Type", MultistatusContentType),
                new("Content-Length", body.Length.ToString(CultureInfo.InvariantCulture)),
            ],
            body);
}
