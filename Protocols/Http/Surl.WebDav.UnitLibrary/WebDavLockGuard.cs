using Surl.Content;

namespace Surl.WebDav;

/// <summary>
/// Refuses a write to a locked resource unless the request submits the lock's token in its <c>If</c> field (RFC 4918
/// sections 7.4, 7.5, 10.4 and 11.3, ADR-0213 decision 7). The WebDAV answerers use it, and the HTTP server calls it for a
/// <c>PUT</c>, which stays in its own answerer.
/// </summary>
/// <param name="state">The locks.</param>
/// <param name="store">The content store that knows the peer-made links, so that a lock on a resource stands in the way under
/// every name of it (ADR-0242 decision 8); <see langword="null"/> follows none.</param>
public sealed class WebDavLockGuard(WebDavState state, ContentStore? store = null)
{
    private readonly WebDavState state = state ?? throw new ArgumentNullException(nameof(state));

    /// <summary>
    /// Judges a write.
    /// </summary>
    /// <remarks>
    /// <c>400</c> for an <c>If</c> field that is malformed. When the field has a list for the resource and none holds
    /// (a state token that is no lock of the resource, an entity tag that is not its current one) the answer is <c>412</c>.
    /// Otherwise a lock in the way whose token the field does not submit is <c>423 Locked</c> with the
    /// <c>lock-token-submitted</c> precondition naming the locked resource. A plain answer has no body.
    /// </remarks>
    /// <param name="request">The request; its path and <c>If</c> field are read.</param>
    /// <param name="kind">What the write does.</param>
    /// <param name="currentETag">The resource's current entity tag with its quotes; <see langword="null"/> when it has none.</param>
    /// <param name="untaggedListsApply">Whether a list with no resource tag speaks of this resource; it speaks only of the request
    /// URI, so a <c>COPY</c> or <c>MOVE</c> clears it when it judges the destination (section 10.4).</param>
    /// <param name="descendantLocksAsMultistatus">Whether locks below the resource that are the only ones in the way are answered
    /// with a <c>207</c> naming each with <c>423</c> (section 9.6.1, as <c>DELETE</c> asks) instead of the plain <c>423</c>.</param>
    /// <returns>The refusal; <see langword="null"/> when the write may go on.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="request"/> is null.</exception>
    public WebDavAnswer? RefusalOf(WebDavRequest request, WebDavWriteKind kind, string? currentETag, bool untaggedListsApply = true, bool descendantLocksAsMultistatus = false)
    {
        ArgumentNullException.ThrowIfNull(request);
        WebDavPlace place = WebDavPlace.Of(store, request.RequestPath, request.Caller);
        IReadOnlyList<WebDavLock> blocking = BlockingAt(place, kind);
        if (request.IfField is null)
        {
            return Refusal(place, blocking, descendantLocksAsMultistatus);
        }

        if (WebDavIfField.Parse(request.IfField) is not { } lists)
        {
            return WebDavWriteTarget.Plain(400);
        }

        WebDavIfOutcome outcome = WebDavIfField.Evaluate(TaggedByResource(lists, request.Caller), place.ResourceKey, currentETag, [.. blocking.Select(held => held.Token)], untaggedListsApply);
        if (outcome.HasApplicableList && !outcome.IsSatisfied)
        {
            return WebDavWriteTarget.Plain(412);
        }

        return Refusal(place, [.. blocking.Where(held => !outcome.SubmittedTokens.Contains(held.Token))], descendantLocksAsMultistatus);
    }

    // A write through a link changes the target, so its locks count, with those reaching the link's own name from above. One
    // that takes the link away changes the folder holding it, and the locks of the target still stand under this name.
    private IReadOnlyList<WebDavLock> BlockingAt(WebDavPlace place, WebDavWriteKind kind)
    {
        if (!place.IsLink)
        {
            return state.Locks.LocksBlocking(place.ResourceKey, kind);
        }

        bool takesTheName = kind == WebDavWriteKind.RemovesTree;
        IReadOnlyList<WebDavLock> atResource = state.Locks.LocksBlocking(place.ResourceKey, takesTheName ? WebDavWriteKind.ChangesResource : kind);
        IReadOnlyList<WebDavLock> atName = state.Locks.LocksBlocking(place.NameKey, takesTheName ? kind : WebDavWriteKind.ChangesResource);
        return [.. atResource.Union(atName)];
    }

    // A tag may name the resource by any of its names.
    private IReadOnlyList<WebDavIfList> TaggedByResource(IReadOnlyList<WebDavIfList> lists, ContentCaller caller) =>
        [.. lists.Select(list => list.TagKey is { Length: > 0 } tag ? list with { TagKey = WebDavPlace.Of(store, tag, caller).ResourceKey } : list)];

    // RFC 4918 section 9.6.1: when only locks below the resource are in the way, a 207 names each locked member with 423 and
    // not the resource (no 424 for DELETE). A lock on the resource or above it is the plain 423 naming that lock.
    private static WebDavAnswer? Refusal(WebDavPlace place, IReadOnlyList<WebDavLock> missed, bool descendantLocksAsMultistatus)
    {
        if (missed.Count == 0)
        {
            return null;
        }

        return descendantLocksAsMultistatus && missed.All(held => WebDavLockTable.IsUnder(held.Key, place.ResourceKey))
            ? WebDavWriteTarget.MultistatusOf(missed.Select(held => place.Shown(held.Key)).Distinct(StringComparer.Ordinal).Select(lockedKey => new KeyValuePair<string, string>(lockedKey, "HTTP/1.1 423 Locked")))
            : WebDavWriteTarget.Locked(place.Shown(missed[0].Key));
    }
}
