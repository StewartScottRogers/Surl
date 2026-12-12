namespace Surl.WebDav;

/// <summary>
/// Refuses a write to a locked resource unless the request submits the lock's token in its <c>If</c> field (RFC 4918
/// sections 7.4, 7.5, 10.4 and 11.3, ADR-0213 decision 7). The WebDAV answerers use it, and the HTTP server calls it for a
/// <c>PUT</c>, which stays in its own answerer.
/// </summary>
/// <param name="state">The locks.</param>
public sealed class WebDavLockGuard(WebDavState state)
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
        string key = WebDavHref.KeyOf(WebDavHref.Of(request.RequestPath, false));
        IReadOnlyList<WebDavLock> blocking = state.Locks.LocksBlocking(key, kind);
        if (request.IfField is null)
        {
            return Refusal(key, blocking, descendantLocksAsMultistatus);
        }

        if (WebDavIfField.Parse(request.IfField) is not { } lists)
        {
            return WebDavWriteTarget.Plain(400);
        }

        WebDavIfOutcome outcome = WebDavIfField.Evaluate(lists, key, currentETag, [.. blocking.Select(held => held.Token)], untaggedListsApply);
        if (outcome.HasApplicableList && !outcome.IsSatisfied)
        {
            return WebDavWriteTarget.Plain(412);
        }

        return Refusal(key, [.. blocking.Where(held => !outcome.SubmittedTokens.Contains(held.Token))], descendantLocksAsMultistatus);
    }

    // RFC 4918 section 9.6.1: when only locks below the resource are in the way, a 207 names each locked member with 423 and
    // not the resource (no 424 for DELETE). A lock on the resource or above it is the plain 423 naming that lock.
    private static WebDavAnswer? Refusal(string key, IReadOnlyList<WebDavLock> missed, bool descendantLocksAsMultistatus)
    {
        if (missed.Count == 0)
        {
            return null;
        }

        return descendantLocksAsMultistatus && missed.All(held => WebDavLockTable.IsUnder(held.Key, key))
            ? WebDavWriteTarget.MultistatusOf(missed.Select(held => held.Key).Distinct(StringComparer.Ordinal).Select(lockedKey => new KeyValuePair<string, string>(lockedKey, "HTTP/1.1 423 Locked")))
            : WebDavWriteTarget.Locked(missed[0].Key);
    }
}
