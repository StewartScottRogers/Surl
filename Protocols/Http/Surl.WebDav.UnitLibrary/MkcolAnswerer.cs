using Surl.Content;

namespace Surl.WebDav;

/// <summary>
/// Answers a <c>MKCOL</c> with the folder it makes in the content store (RFC 4918 section 9.3, ADR-0213 decision 5).
/// </summary>
/// <remarks>
/// <c>201</c> with <c>Content-Length: 0</c> when the folder was made; <c>405</c> when something already has the path;
/// <c>409</c> when the folder above it does not exist (no folder is ever made on the way); <c>415</c> when the request has
/// a body, which is never read; <c>403</c> when the store refuses (uploads off, a hidden name, a share the caller may not
/// write) or the path is a traversal; <c>400</c> for a malformed path; <c>414</c> for an overlong one. The content store
/// publishes the <c>Created</c> change. A plain error has no body: the HTTP server writes its own error text.
/// </remarks>
/// <param name="store">The content store the folder is made in.</param>
/// <param name="state">When given, a folder made inside a locked folder is <c>423</c> unless the <c>If</c> field submits the
/// lock's token (<see cref="WebDavLockGuard"/>).</param>
public sealed class MkcolAnswerer(ContentStore store, WebDavState? state = null)
{
    private readonly ContentStore store = store ?? throw new ArgumentNullException(nameof(store));
    private readonly WebDavLockGuard? guard = state is null ? null : new WebDavLockGuard(state, store);

    /// <summary>
    /// Answers a <c>MKCOL</c>.
    /// </summary>
    /// <param name="request">The path and body; the <c>Depth</c> field is not read.</param>
    /// <returns>The answer.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="request"/> is null.</exception>
    public WebDavAnswer Answer(WebDavRequest request)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (request.Body.Length > 0)
        {
            return WebDavWriteTarget.Plain(415);
        }

        if (WebDavWriteTarget.RefusalOf(store, request, out ContentPathMapping mapping) is { } refusal)
        {
            return refusal;
        }

        if (guard?.RefusalOf(request, WebDavWriteKind.AddsMember, null) is { } locked)
        {
            return locked;
        }

        return store.CreateDirectory(mapping) switch
        {
            ContentChangeResult.Done => WebDavWriteTarget.Empty(201),
            ContentChangeResult.Exists => WebDavWriteTarget.Plain(405),
            ContentChangeResult.NoSuchDirectory => WebDavWriteTarget.Plain(409),
            _ => WebDavWriteTarget.Plain(403),
        };
    }
}
