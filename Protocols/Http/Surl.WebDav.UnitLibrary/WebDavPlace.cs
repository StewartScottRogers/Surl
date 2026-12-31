using Surl.Content;

namespace Surl.WebDav;

/// <summary>
/// The keys of <see cref="WebDavState"/> a request path stands for once peer-made links are followed: a dead property or a
/// lock is its resource's, whichever name reaches it (ADR-0242 decision 8).
/// </summary>
/// <param name="RequestKey">The key of the path as the request names it.</param>
/// <param name="NameKey">Where the name itself is: links in the folders above it followed, a link as its last segment not.</param>
/// <param name="ResourceKey">The resource the name reaches: what dead properties and locks are kept under.</param>
internal sealed record WebDavPlace(string RequestKey, string NameKey, string ResourceKey)
{
    /// <summary>Whether the last segment is a peer-made link.</summary>
    public bool IsLink => NameKey != ResourceKey;

    /// <summary>The place a request path stands for.</summary>
    /// <param name="store">The content store that knows the links; <see langword="null"/> follows none.</param>
    /// <param name="requestPath">A request path.</param>
    /// <param name="caller">Who asks.</param>
    /// <returns>The place.</returns>
    public static WebDavPlace Of(ContentStore? store, string requestPath, ContentCaller caller)
    {
        string requestKey = KeyOfRequestPath(requestPath);
        if (store is null || requestKey == "/")
        {
            return new WebDavPlace(requestKey, requestKey, requestKey);
        }

        int slash = requestKey.LastIndexOf('/');
        string folder = slash == 0 ? "/" : requestKey[..slash];
        string nameKey = KeyOfRequestPath(store.RequestPathThroughPeerLinks(folder, caller)).TrimEnd('/') + requestKey[slash..];
        return new WebDavPlace(requestKey, nameKey, KeyOfRequestPath(store.RequestPathThroughPeerLinks(requestKey, caller)));
    }

    /// <summary>
    /// How an answer names a locked resource, so that it never says what a link in the request path names: a resource
    /// under the requested one is named under the requested path, one on or above the requested path as it is, and any
    /// other as the requested path.
    /// </summary>
    /// <param name="lockedKey">The key the lock is kept under.</param>
    /// <returns>The key to answer with.</returns>
    public string Shown(string lockedKey)
    {
        if (RequestKey == ResourceKey)
        {
            return lockedKey;
        }

        if (WebDavLockTable.IsUnder(lockedKey, ResourceKey))
        {
            return RequestKey.TrimEnd('/') + lockedKey[ResourceKey.TrimEnd('/').Length..];
        }

        return lockedKey == RequestKey || WebDavLockTable.IsUnder(RequestKey, lockedKey) ? lockedKey : RequestKey;
    }

    /// <summary>The locks on the resource and those reaching the name from above, each once, named as <see cref="Shown"/> does.</summary>
    /// <param name="locks">The locks.</param>
    /// <returns>The locks to list.</returns>
    public IEnumerable<WebDavLock> LocksShown(WebDavLockTable locks) =>
        locks.LocksCovering(ResourceKey).Union(locks.LocksCovering(NameKey)).Select(held => held with { Key = Shown(held.Key) });

    private static string KeyOfRequestPath(string requestPath) => WebDavHref.KeyOf(WebDavHref.Of(requestPath, false));
}
