using System.Globalization;
using System.Xml.Linq;
using Surl.Content;

namespace Surl.WebDav;

/// <summary>
/// Answers a <c>DELETE</c> by removing a file, or a folder with everything in it, from the content store (RFC 4918
/// section 9.6, ADR-0213 decision 5).
/// </summary>
/// <remarks>
/// <para>
/// A peer-made link is deleted as itself, whatever it names, and a walk never enters one: a folder's links, dangling ones
/// too, are removed and their targets left (ADR-0242 decisions 5 and 8).
/// </para>
/// <para>
/// <c>204</c> when everything went. A missing path is <c>404</c>; the served root is <c>403</c> before anything is
/// removed. A folder is emptied member by member and removed last, by a loop here: the content store has no recursive
/// delete, so FTP's <c>RMD</c> keeps refusing a full folder. When a member cannot be removed (a read-only file, a folder
/// holding an entry the listing hides, a share the caller may not write) the answer is <c>207</c> naming each such member
/// with <c>403</c>; every folder above a failed member is kept and left out of the list, as section 9.6.1
/// says, and the rest of the tree is still removed. A <c>Depth</c> other than <c>infinity</c> on a folder is <c>400</c>;
/// on a file it is ignored.
/// </para>
/// <para>
/// The walk is bounded: a folder nested <see cref="MaxFolderDepth"/> deep or more is kept and named as a failure, and the
/// <c>207</c> names at most <see cref="MaxFailuresNamed"/> members. A request body is never read. The content store
/// publishes one <c>Deleted</c> change per removed entry.
/// </para>
/// </remarks>
/// <param name="store">The content store the entries are removed from.</param>
/// <param name="state">When given, the dead properties and locks of each removed entry are dropped with it (ADR-0213
/// decisions 6 and 7), and a <c>DELETE</c> that a lock on the resource, above it or below it stands in the way of is refused
/// unless the <c>If</c> field submits the token (<see cref="WebDavLockGuard"/>): <c>423</c> for a lock on the resource or above it,
/// and when only members hold locks a <c>207</c> naming each locked member with <c>423</c>, nothing deleted (section 9.6.1).</param>
public sealed class DeleteAnswerer(ContentStore store, WebDavState? state = null)
{
    /// <summary>The deepest folder a <c>DELETE</c> removes, counted from the request's own folder as 0.</summary>
    public const int MaxFolderDepth = 64;

    /// <summary>The most failed members one <c>207</c> names.</summary>
    public const int MaxFailuresNamed = 10_000;

    private readonly ContentStore store = store ?? throw new ArgumentNullException(nameof(store));
    private readonly WebDavLockGuard? guard = state is null ? null : new WebDavLockGuard(state, store);

    /// <summary>
    /// Answers a <c>DELETE</c>.
    /// </summary>
    /// <param name="request">The path, <c>Depth</c> field and caller; the body is not read.</param>
    /// <param name="cancellationToken">Checked while a folder is listed.</param>
    /// <returns>The answer.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="request"/> is null.</exception>
    public WebDavAnswer Answer(WebDavRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (WebDavWriteTarget.RefusalOf(store, request, out ContentPathMapping mapping) is { } refusal)
        {
            return refusal;
        }

        ContentPathMapping named = WebDavWriteTarget.OfLinkItselfOr(store, request, mapping);
        bool isLink = store.GetPeerLinkStatus(named) is not null;
        ContentEntryStatus? status = store.GetEntryStatus(named);
        if (status is null && !isLink)
        {
            return WebDavWriteTarget.Plain(404);
        }

        string? eTag = status is null ? null : WebDavWriteTarget.ETagOf(status);
        if (guard?.RefusalOf(request, WebDavWriteKind.RemovesTree, eTag, descendantLocksAsMultistatus: true) is { } locked)
        {
            return locked;
        }

        return isLink || status!.Kind == ContentEntryKind.File
            ? WebDavWriteTarget.Plain(DeleteFileAndItsProperties(named, request.RequestPath, isLink, request.Caller) ? 204 : 403)
            : AnswerForWholeFolder(request, named, cancellationToken);
    }

    private WebDavAnswer AnswerForWholeFolder(WebDavRequest request, ContentPathMapping mapping, CancellationToken cancellationToken)
    {
        if (WebDavHref.LastSegmentOf(request.RequestPath).Length == 0)
        {
            return WebDavWriteTarget.Plain(403);
        }

        return WebDavDepthField.Read(request.DepthField) == WebDavDepth.Infinity
            ? AnswerForFolder(request, mapping, cancellationToken)
            : WebDavWriteTarget.Plain(400);
    }

    private WebDavAnswer AnswerForFolder(WebDavRequest request, ContentPathMapping mapping, CancellationToken cancellationToken)
    {
        List<string> failures = [];
        var walk = new Walk(request.Caller, failures, cancellationToken);
        return RemoveFolder(walk, request.RequestPath, mapping, 0) ? WebDavWriteTarget.Plain(204) : MultistatusOf(failures);
    }

    // True when the folder and everything in it is gone. Every false return has named a failure (up to the cap).
    private bool RemoveFolder(Walk walk, string requestPath, ContentPathMapping mapping, int depth)
    {
        if (depth >= MaxFolderDepth)
        {
            walk.Fail(requestPath, true);
            return false;
        }

        bool contentsGone = true;
        // The links first, dangling ones too, each removed as itself; then everything that is no link.
        IEnumerable<ContentDirectoryEntry> members = store.ListPeerLinksWhateverTheListingSwitchSays(mapping, walk.CancellationToken)
            .Concat(store.ListDirectoryWhateverTheListingSwitchSays(mapping, walk.CancellationToken).Entries.Where(entry => !entry.IsPeerLink));
        foreach (ContentDirectoryEntry member in members)
        {
            string memberPath = requestPath.TrimEnd('/') + "/" + Uri.EscapeDataString(member.Name);
            contentsGone &= RemoveMember(walk, memberPath, member, depth + 1);
        }

        if (!contentsGone)
        {
            return false;
        }

        string key = WebDavPlace.Of(store, requestPath, walk.Caller).ResourceKey;
        bool removed = store.RemoveEmptyDirectory(mapping) == ContentChangeResult.Done;
        if (removed)
        {
            state?.DropTree(key, walk.Caller.ExchangeId);
        }
        else
        {
            walk.Fail(requestPath, true);
        }

        return removed;
    }

    // A link's properties and locks are its target's, which stays (ADR-0242 decision 8).
    private bool DeleteFileAndItsProperties(ContentPathMapping mapping, string requestPath, bool isLink, ContentCaller caller)
    {
        string key = WebDavPlace.Of(store, requestPath, caller).ResourceKey;
        bool removed = store.DeleteFile(mapping) == ContentChangeResult.Done;
        if (removed && !isLink)
        {
            state?.DropTree(key, caller.ExchangeId);
        }

        return removed;
    }

    private bool RemoveMember(Walk walk, string memberPath, ContentDirectoryEntry member, int depth)
    {
        bool isFolder = member.Kind == ContentEntryKind.Directory;
        ContentPathMapping mapping = store.MapRequestPathForCaller(memberPath, walk.Caller);

        // A listed member always maps: the listing applies the same segment checks the mapping does.
        if (isFolder)
        {
            return RemoveFolder(walk, memberPath, mapping, depth);
        }

        bool removed = DeleteFileAndItsProperties(mapping, memberPath, member.IsPeerLink, walk.Caller);
        if (!removed)
        {
            walk.Fail(memberPath, false);
        }

        return removed;
    }

    private static WebDavAnswer MultistatusOf(List<string> failures)
    {
        byte[] body = MultistatusWriter.Write(failures.Select(href => new XElement(
            WebDavNames.Response,
            new XElement(WebDavNames.Href, href),
            new XElement(WebDavNames.Status, "HTTP/1.1 403 Forbidden"))));
        return new WebDavAnswer(
            207,
            [
                new("Content-Type", "application/xml; charset=utf-8"),
                new("Content-Length", body.Length.ToString(CultureInfo.InvariantCulture)),
            ],
            body);
    }

    private sealed class Walk(ContentCaller caller, List<string> failures, CancellationToken cancellationToken)
    {
        public ContentCaller Caller { get; } = caller;

        public CancellationToken CancellationToken { get; } = cancellationToken;

        public void Fail(string requestPath, bool isFolder)
        {
            if (failures.Count < MaxFailuresNamed)
            {
                failures.Add(WebDavHref.Of(requestPath, isFolder));
            }
        }
    }
}
