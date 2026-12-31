using System.Globalization;
using Surl.Content;

namespace Surl.WebDav;

/// <summary>
/// Answers a <c>LOCK</c> by making, or refreshing, a write lock (RFC 4918 section 9.10, ADR-0213 decision 7).
/// </summary>
/// <remarks>
/// <para>
/// A body (<c>lockinfo</c>, exclusive or shared write scope, an optional <c>owner</c> of at most
/// <see cref="LockInfoReader.MaxOwnerBytes"/> bytes) makes a lock: <c>200</c> for a resource that exists, <c>201</c> when the path
/// maps to nothing and an empty file is made for it (section 9.10.4); both carry the <c>prop</c> body with the
/// <c>lockdiscovery</c> of the new lock and a <c>Lock-Token</c> field. <c>Depth</c> is <c>0</c> or <c>infinity</c> (also when
/// absent; on a file it makes no difference); another value is <c>400</c>. A lock that conflicts with one held on the resource or above it is <c>423</c>, one that conflicts only with locks below the folder is <c>207</c> naming each with <c>423</c> and the folder with <c>424</c> (section 9.10.3), a
/// file made inside a locked folder without its token too. The timeout is the first <c>Second-N</c> of the <c>Timeout</c> field up
/// to <see cref="WebDavLockTable.MaxSeconds"/>, else <see cref="WebDavLockTable.DefaultSeconds"/>.
/// </para>
/// <para>
/// No body refreshes (section 9.10.2): the <c>If</c> field names the lock by token and its timeout starts again from now;
/// <c>200</c> with the <c>prop</c> body, <c>400</c> with no <c>If</c> field or a malformed one, <c>412</c> when no lock of the
/// resource has a token it names. A body that is not a <c>lockinfo</c> is <c>400</c>, one over 1 MiB <c>413</c>; a path the
/// store refuses is as for the other writes; a file that could not be made is <c>409</c> with no folder above it, <c>507</c>
/// when it is too large for the store and otherwise <c>403</c>. A plain error has no body.
/// </para>
/// </remarks>
/// <param name="store">The content store the path is checked against and the empty file is made in.</param>
/// <param name="state">The locks.</param>
public sealed class LockAnswerer(ContentStore store, WebDavState state)
{
    private readonly ContentStore store = store ?? throw new ArgumentNullException(nameof(store));
    private readonly WebDavState state = state ?? throw new ArgumentNullException(nameof(state));
    private readonly WebDavLockGuard guard = new(state, store);

    /// <summary>
    /// Answers a <c>LOCK</c>.
    /// </summary>
    /// <param name="request">The path, <c>Depth</c>, <c>If</c> and <c>Timeout</c> fields, body and caller.</param>
    /// <param name="cancellationToken">Checked while an empty file is made.</param>
    /// <returns>The answer.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="request"/> is null.</exception>
    public async Task<WebDavAnswer> AnswerAsync(WebDavRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        WebDavDepth depth = WebDavDepthField.Read(request.DepthField);
        if (request.Body.Length > WebDavXml.MaxBodyBytes)
        {
            return WebDavWriteTarget.Plain(413);
        }

        if (WebDavWriteTarget.RefusalOf(store, request, out ContentPathMapping mapping) is { } refusal)
        {
            return refusal;
        }

        if (depth is not (WebDavDepth.Zero or WebDavDepth.Infinity))
        {
            return WebDavWriteTarget.Plain(400);
        }

        ContentEntryStatus? status = store.GetEntryStatus(mapping);
        WebDavPlace place = WebDavPlace.Of(store, request.RequestPath, request.Caller);
        if (request.Body.Length == 0)
        {
            return status is null ? WebDavWriteTarget.Plain(404) : Refresh(request, place);
        }

        if (LockInfoReader.Read(request.Body) is not { } info)
        {
            return WebDavWriteTarget.Plain(400);
        }

        if (IsLockedAboveTheLink(place, info))
        {
            return WebDavWriteTarget.Locked(place.RequestKey);
        }

        return status is null
            ? await MakeFileAndLockAsync(request, mapping, place, info, cancellationToken).ConfigureAwait(false)
            : Grant(request, place, info, status.Kind == ContentEntryKind.Directory && depth == WebDavDepth.Infinity, 200, out _);
    }

    // The table judges a lock at the link's target; a lock on a folder above the link reaches the name asked for as well.
    private bool IsLockedAboveTheLink(WebDavPlace place, LockInfo info) =>
        place.IsLink && state.Locks.LocksCovering(place.NameKey).Any(held => held.IsExclusive || info.IsExclusive);

    private WebDavAnswer Refresh(WebDavRequest request, WebDavPlace place)
    {
        if (request.IfField is null || WebDavIfField.Parse(request.IfField) is not { } lists)
        {
            return WebDavWriteTarget.Plain(400);
        }

        IReadOnlyList<string> tokens = WebDavIfField.PositiveTokens(lists);
        int seconds = WebDavTimeoutField.Read(request.TimeoutField);
        WebDavLock? refreshed = state.Locks.Refresh(place.ResourceKey, tokens, seconds, request.Caller.ExchangeId)
            ?? state.Locks.Refresh(place.NameKey, tokens, seconds, request.Caller.ExchangeId);
        return refreshed is null ? WebDavWriteTarget.Plain(412) : Answered(200, refreshed, place, withToken: false);
    }

    private async Task<WebDavAnswer> MakeFileAndLockAsync(WebDavRequest request, ContentPathMapping mapping, WebDavPlace place, LockInfo info, CancellationToken cancellationToken)
    {
        if (guard.RefusalOf(request, WebDavWriteKind.AddsMember, null) is { } locked)
        {
            return locked;
        }

        WebDavAnswer answer = Grant(request, place, info, false, 201, out WebDavLock? granted);
        if (granted is null)
        {
            return answer;
        }

        ContentUploadResult written = await store.WriteUploadAsync(mapping, Stream.Null, cancellationToken).ConfigureAwait(false);
        if (written == ContentUploadResult.Written)
        {
            return answer;
        }

        state.Locks.Release(place.ResourceKey, granted.Token, request.Caller.AccountName, request.Caller.ExchangeId);
        return WebDavWriteTarget.Plain(written == ContentUploadResult.TooLarge ? 507 : ParentIsMissing(request) ? 409 : 403);
    }

    private WebDavAnswer Grant(WebDavRequest request, WebDavPlace place, LockInfo info, bool deep, int successStatus, out WebDavLock? granted)
    {
        WebDavLockGrant result = state.Locks.TryGrant(
            place.ResourceKey,
            info.IsExclusive,
            deep,
            info.OwnerXml,
            request.Caller.AccountName,
            WebDavTimeoutField.Read(request.TimeoutField),
            out granted,
            out IReadOnlyList<WebDavLock> conflicting,
            request.Caller.ExchangeId);
        return result switch
        {
            WebDavLockGrant.Granted => Answered(successStatus, granted!, place, withToken: true),
            WebDavLockGrant.Conflict => ConflictAnswer(request, place, conflicting),
            _ => WebDavWriteTarget.Plain(507),
        };
    }

    // RFC 4918 section 9.10.3: when only locks below the Request-URI are in the way, a 207 names each of them with 423 and the
    // Request-URI with 424. A lock on the resource itself or above it is a plain 423 naming the resource, as before.
    private static WebDavAnswer ConflictAnswer(WebDavRequest request, WebDavPlace place, IReadOnlyList<WebDavLock> conflicting)
    {
        if (!conflicting.All(held => WebDavLockTable.IsUnder(held.Key, place.ResourceKey)))
        {
            return WebDavWriteTarget.Locked(place.RequestKey);
        }

        return WebDavWriteTarget.MultistatusOf(
            conflicting
                .Select(held => place.Shown(held.Key))
                .Distinct(StringComparer.Ordinal)
                .Select(lockedKey => new KeyValuePair<string, string>(lockedKey, "HTTP/1.1 423 Locked"))
                .Append(new KeyValuePair<string, string>(WebDavHref.Of(request.RequestPath, true), "HTTP/1.1 424 Failed Dependency")));
    }

    private bool ParentIsMissing(WebDavRequest request)
    {
        string trimmed = request.RequestPath.TrimEnd('/');
        string parent = trimmed[..trimmed.LastIndexOf('/')];
        ContentPathMapping mapping = store.MapRequestPathForCaller(parent.Length == 0 ? "/" : parent, request.Caller);
        return store.GetEntryStatus(mapping)?.Kind != ContentEntryKind.Directory;
    }

    private WebDavAnswer Answered(int statusCode, WebDavLock held, WebDavPlace place, bool withToken)
    {
        byte[] body = MultistatusWriter.WriteProp(WebDavLockXml.LockDiscovery([held with { Key = place.Shown(held.Key) }], state.Locks.Now));
        List<KeyValuePair<string, string>> fields =
        [
            new("Content-Type", "application/xml; charset=utf-8"),
            new("Content-Length", body.Length.ToString(CultureInfo.InvariantCulture)),
        ];
        if (withToken)
        {
            fields.Add(new("Lock-Token", "<" + held.Token + ">"));
        }

        return new WebDavAnswer(statusCode, fields, body);
    }
}
