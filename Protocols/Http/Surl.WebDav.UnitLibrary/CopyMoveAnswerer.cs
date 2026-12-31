using System.Globalization;
using System.Xml.Linq;
using Surl.Content;

namespace Surl.WebDav;

/// <summary>
/// Answers a <c>COPY</c> or a <c>MOVE</c> of a file or a folder to the <c>Destination</c> on the same listener (RFC 4918
/// sections 9.8 and 9.9, ADR-0213 decision 5).
/// </summary>
/// <remarks>
/// <para>
/// <c>Destination</c> is required (<c>400</c>); another authority is <c>502</c>. <c>Overwrite</c> is <c>T</c> (default) or
/// <c>F</c> (<c>400</c> otherwise). <c>201</c> over a missing destination, <c>204</c> over one that is replaced, <c>412</c>
/// over an existing destination with <c>Overwrite: F</c>, <c>409</c> when the destination's folder is missing, <c>403</c>
/// when source and destination are one resource or one is inside the other, also once peer-made links are followed
/// (<see cref="ContentStore.DoPlacesOverlap"/>), <c>404</c> for a missing source. A replaced
/// destination is first deleted as <see cref="DeleteAnswerer"/> does, and its answer is returned if it did not all go.
/// <c>Depth</c> on a folder: <c>COPY</c> takes <c>0</c> (an empty folder is made, with its dead properties) or
/// <c>infinity</c> (the default); <c>MOVE</c> takes only <c>infinity</c>; anything else is <c>400</c>. A file ignores it.
/// </para>
/// <para>
/// A file is copied through memory, one file at a time. A folder is copied by walking it, at most
/// <see cref="MaxFolderDepth"/> levels deep, naming at most <see cref="MaxFailuresNamed"/> members that could not be copied
/// in a <c>207</c> (<c>403</c> refused, <c>507</c> no space). A <c>MOVE</c> renames within a share
/// and otherwise copies, then deletes the source only when everything was copied. Dead properties go with each resource
/// (a <c>COPY</c> copies them, a <c>MOVE</c> moves them) and live properties are recomputed. With a <see cref="WebDavState"/>
/// the destination's locks (and the source's, for <c>MOVE</c>) must be submitted in <c>If</c> (<see cref="WebDavLockGuard"/>),
/// and a moved resource's locks are dropped. The content store publishes each change. A plain error has no body; a success
/// has none either.
/// </para>
/// </remarks>
/// <param name="store">The content store copied within.</param>
/// <param name="state">When given, dead properties and locks are honoured as above.</param>
public sealed class CopyMoveAnswerer(ContentStore store, WebDavState? state = null)
{
    /// <summary>The deepest folder a copy takes, counted from the request's own folder as 0.</summary>
    public const int MaxFolderDepth = 64;

    /// <summary>The most failed members one <c>207</c> names.</summary>
    public const int MaxFailuresNamed = 10_000;

    private const int Created = 201;

    private readonly ContentStore store = store ?? throw new ArgumentNullException(nameof(store));
    private readonly WebDavLockGuard? guard = state is null ? null : new WebDavLockGuard(state, store);

    /// <summary>
    /// Answers a <c>COPY</c>.
    /// </summary>
    /// <param name="request">The path, fields and caller; the body is not read.</param>
    /// <param name="cancellationToken">Checked while a folder is listed and a file copied.</param>
    /// <returns>The answer.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="request"/> is null.</exception>
    public Task<WebDavAnswer> AnswerCopyAsync(WebDavRequest request, CancellationToken cancellationToken) =>
        AnswerAsync(request, isMove: false, cancellationToken);

    /// <summary>
    /// Answers a <c>MOVE</c>.
    /// </summary>
    /// <param name="request">The path, fields and caller; the body is not read.</param>
    /// <param name="cancellationToken">Checked while a folder is listed and a file copied.</param>
    /// <returns>The answer.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="request"/> is null.</exception>
    public Task<WebDavAnswer> AnswerMoveAsync(WebDavRequest request, CancellationToken cancellationToken) =>
        AnswerAsync(request, isMove: true, cancellationToken);

    private async Task<WebDavAnswer> AnswerAsync(WebDavRequest request, bool isMove, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        (WebDavAnswer? refusal, Job? read) = Read(request, isMove);
        if (refusal is not null)
        {
            return refusal;
        }

        Job job = read!;
        if (Judge(job) is { } judged)
        {
            return judged;
        }

        if (job.DestinationStatus is not null && ReplaceDestination(job) is { } notReplaced)
        {
            return notReplaced;
        }

        return job.IsMove ? await MoveAsync(job, cancellationToken) : await CopyAsync(job, cancellationToken);
    }

    private (WebDavAnswer? Refusal, Job? Job) Read(WebDavRequest request, bool isMove)
    {
        if (WebDavWriteTarget.RefusalOf(store, request, out ContentPathMapping source) is { } sourceRefusal)
        {
            return (sourceRefusal, null);
        }

        // A MOVE renames a link itself, live or dangling; a COPY reads its target.
        source = isMove ? WebDavWriteTarget.OfLinkItselfOr(store, request, source) : source;
        if (StatusOf(source, isMove) is not { } status)
        {
            return (WebDavWriteTarget.Plain(404), null);
        }

        if (WebDavDestination.PathOf(request.DestinationField, request.HostField, out int pathRefusal) is not { } destinationPath)
        {
            return (WebDavWriteTarget.Plain(pathRefusal), null);
        }

        bool? overwrite = WebDavDestination.OverwriteOf(request.OverwriteField);
        bool? deep = DeepOf(WebDavDepthField.Read(request.DepthField), isMove, status.Kind == ContentEntryKind.Directory);
        if (overwrite is null || deep is null)
        {
            return (WebDavWriteTarget.Plain(400), null);
        }

        // A link is renamed as a file is, so its new name takes no trailing slash.
        if (isMove && store.GetPeerLinkStatus(source) is not null)
        {
            destinationPath = destinationPath.TrimEnd('/');
        }

        WebDavRequest destinationRequest = request with { RequestPath = destinationPath, DepthField = "infinity" };
        if (WebDavWriteTarget.RefusalOf(store, destinationRequest, out ContentPathMapping destination) is { } destinationRefusal)
        {
            return (destinationRefusal, null);
        }

        return (null, new Job(request, destinationRequest, source, destination, status, StatusOf(destination, isMove), overwrite.Value, deep.Value, isMove));
    }

    // What is at the path; for a MOVE a dangling link is there too, as an entry of no kind.
    private ContentEntryStatus? StatusOf(ContentPathMapping mapping, bool isMove) =>
        store.GetEntryStatus(mapping)
        ?? (isMove && store.GetPeerLinkStatus(mapping) is { } link ? new ContentEntryStatus(link.Kind, link.Length, link.LastModifiedUtc) : null);

    // Whether the walk takes a folder's members; null when the Depth field is not allowed.
    private static bool? DeepOf(WebDavDepth depth, bool isMove, bool isFolder) =>
        (isFolder, depth, isMove) switch
        {
            (false, _, _) => true,
            (true, WebDavDepth.Infinity, _) => true,
            (true, WebDavDepth.Zero, false) => false,
            _ => null,
        };

    private WebDavAnswer? Judge(Job job)
    {
        string sourceKey = KeyOf(job.Request.RequestPath);
        string destinationKey = KeyOf(job.DestinationRequest.RequestPath);
        if (IsWithin(sourceKey, destinationKey) || IsWithin(destinationKey, sourceKey)
            || store.DoPlacesOverlap(job.Source, followsSourceLink: !job.IsMove, job.Destination))
        {
            return WebDavWriteTarget.Plain(403);
        }

        if (job.DestinationStatus is not null && !job.Overwrite)
        {
            return WebDavWriteTarget.Plain(412);
        }

        if (!DestinationFolderExists(job))
        {
            return WebDavWriteTarget.Plain(409);
        }

        return LockRefusal(job);
    }

    private WebDavAnswer? LockRefusal(Job job)
    {
        if (job.IsMove && guard?.RefusalOf(job.Request, WebDavWriteKind.RemovesTree, WebDavWriteTarget.ETagOf(job.SourceStatus)) is { } sourceLocked)
        {
            return sourceLocked;
        }

        ContentEntryStatus? existing = job.DestinationStatus;
        WebDavWriteKind kind = existing is null ? WebDavWriteKind.AddsMember : WebDavWriteKind.RemovesTree;
        string? eTag = existing is null ? null : WebDavWriteTarget.ETagOf(existing);
        return guard?.RefusalOf(job.DestinationRequest, kind, eTag, untaggedListsApply: false);
    }

    private bool DestinationFolderExists(Job job)
    {
        string path = job.DestinationRequest.RequestPath.TrimEnd('/');
        int lastSlash = path.LastIndexOf('/');
        string parent = lastSlash <= 0 ? "/" : path[..lastSlash];
        ContentPathMapping mapping = store.MapRequestPathForCaller(parent, job.Request.Caller);
        return store.GetEntryStatus(mapping) is { Kind: ContentEntryKind.Directory };
    }

    private WebDavAnswer? ReplaceDestination(Job job)
    {
        WebDavAnswer deleted = new DeleteAnswerer(store, state).Answer(job.DestinationRequest, CancellationToken.None);
        return deleted.StatusCode == 204 ? null : deleted;
    }

    private async Task<WebDavAnswer> CopyAsync(Job job, CancellationToken cancellationToken)
    {
        var walk = new Walk(job.Request.Caller, job.Deep, cancellationToken);
        int code = await CopyEntryAsync(walk, job.Request.RequestPath, job.DestinationRequest.RequestPath, job.SourceStatus, 0);
        if (code != Created)
        {
            return WebDavWriteTarget.Plain(code);
        }

        return walk.Failures.Count > 0 ? MultistatusOf(walk.Failures) : Succeeded(job);
    }

    private async Task<WebDavAnswer> MoveAsync(Job job, CancellationToken cancellationToken)
    {
        bool isLink = store.GetPeerLinkStatus(job.Source) is not null;
        string from = ResourceKeyOf(job.Request.RequestPath, job.Request.Caller);
        string to = ResourceKeyOf(job.DestinationRequest.RequestPath, job.Request.Caller);
        if (store.RenameEntry(job.Source, job.Destination) == ContentChangeResult.Done)
        {
            // A link's properties and locks are its target's, which stays where it is.
            if (!isLink)
            {
                state?.MoveProperties(from, to, job.Request.Caller.ExchangeId);
                state?.Locks.DropTree(from, job.Request.Caller.ExchangeId);
            }

            return Succeeded(job);
        }

        // A dangling link that cannot be renamed has nothing to copy.
        if (job.SourceStatus.Kind == ContentEntryKind.None)
        {
            return WebDavWriteTarget.Plain(403);
        }

        // The copy reads through a link the rename would have taken itself, so it could copy into itself after all.
        if (store.DoPlacesOverlap(job.Source, followsSourceLink: true, job.Destination))
        {
            return WebDavWriteTarget.Plain(403);
        }

        WebDavAnswer copied = await CopyAsync(job with { DestinationStatus = null }, cancellationToken);
        if (copied.StatusCode != Created)
        {
            return copied;
        }

        WebDavAnswer removed = new DeleteAnswerer(store, state).Answer(job.Request with { DepthField = "infinity" }, cancellationToken);
        return removed.StatusCode == 204 ? Succeeded(job) : removed;
    }

    private static WebDavAnswer Succeeded(Job job) =>
        job.DestinationStatus is null ? WebDavWriteTarget.Empty(Created) : WebDavWriteTarget.Plain(204);

    // The status of the entry itself: 201 when it was copied, else why not.
    private async Task<int> CopyEntryAsync(Walk walk, string sourcePath, string destinationPath, ContentEntryStatus status, int depth)
    {
        ContentPathMapping source = store.MapRequestPathForCaller(sourcePath, walk.Caller);
        ContentPathMapping destination = store.MapRequestPathForCaller(destinationPath, walk.Caller);
        int code = status.Kind == ContentEntryKind.Directory
            ? await CopyFolderAsync(walk, sourcePath, destinationPath, source, destination, depth)
            : await CopyFileAsync(walk, source, destination, status.Length ?? 0);
        bool propertiesFit = code != Created || state is null || state.CopyProperties(ResourceKeyOf(sourcePath, walk.Caller), ResourceKeyOf(destinationPath, walk.Caller), walk.Caller.ExchangeId);
        return propertiesFit ? code : 507;
    }

    private async Task<int> CopyFileAsync(Walk walk, ContentPathMapping source, ContentPathMapping destination, long length)
    {
        using var buffer = new MemoryStream();
        await store.CopyFileBytesAsync(source, ContentByteRange.WholeFile(length), buffer, walk.CancellationToken);
        buffer.Position = 0;
        return await store.WriteUploadAsync(destination, buffer, walk.CancellationToken) switch
        {
            ContentUploadResult.Written => Created,
            ContentUploadResult.TooLarge => 507,
            _ => 403,
        };
    }

    private async Task<int> CopyFolderAsync(Walk walk, string sourcePath, string destinationPath, ContentPathMapping source, ContentPathMapping destination, int depth)
    {
        if (depth >= MaxFolderDepth)
        {
            return 403;
        }

        int made = store.CreateDirectory(destination) switch
        {
            ContentChangeResult.Done => Created,
            _ => 403,
        };
        if (made != Created || !walk.Deep)
        {
            return made;
        }

        // A folder reached through a peer-made link is never entered (ADR-0242 decision 5).
        foreach (ContentDirectoryEntry member in store.ListDirectoryWhateverTheListingSwitchSays(source, walk.CancellationToken).Entries
            .Where(entry => entry is not { IsPeerLink: true, Kind: ContentEntryKind.Directory }))
        {
            string name = "/" + Uri.EscapeDataString(member.Name);
            string memberDestination = destinationPath.TrimEnd('/') + name;
            var memberStatus = new ContentEntryStatus(member.Kind, member.Length, member.LastModifiedUtc);
            int code = await CopyEntryAsync(walk, sourcePath.TrimEnd('/') + name, memberDestination, memberStatus, depth + 1);
            if (code != Created)
            {
                walk.Fail(WebDavHref.Of(memberDestination, member.Kind == ContentEntryKind.Directory), code);
            }
        }

        return Created;
    }

    private string ResourceKeyOf(string requestPath, ContentCaller caller) => WebDavPlace.Of(store, requestPath, caller).ResourceKey;

    private static string KeyOf(string requestPath) => WebDavHref.KeyOf(WebDavHref.Of(requestPath, false));

    private static bool IsWithin(string key, string ancestor) => key.StartsWith(ancestor.TrimEnd('/') + "/", StringComparison.Ordinal) || key == ancestor;

    private static WebDavAnswer MultistatusOf(List<KeyValuePair<string, int>> failures)
    {
        byte[] body = MultistatusWriter.Write(failures.Select(failure => new XElement(
            WebDavNames.Response,
            new XElement(WebDavNames.Href, failure.Key),
            new XElement(WebDavNames.Status, "HTTP/1.1 " + failure.Value.ToString(CultureInfo.InvariantCulture) + " " + ReasonOf(failure.Value)))));
        return WebDavWriteTarget.Xml(207, body);
    }

    private static string ReasonOf(int statusCode) =>
        statusCode switch
        {
            507 => "Insufficient Storage",
            _ => "Forbidden",
        };

    private sealed record Job(
        WebDavRequest Request,
        WebDavRequest DestinationRequest,
        ContentPathMapping Source,
        ContentPathMapping Destination,
        ContentEntryStatus SourceStatus,
        ContentEntryStatus? DestinationStatus,
        bool Overwrite,
        bool Deep,
        bool IsMove);

    private sealed class Walk(ContentCaller caller, bool deep, CancellationToken cancellationToken)
    {
        public ContentCaller Caller { get; } = caller;

        public bool Deep { get; } = deep;

        public CancellationToken CancellationToken { get; } = cancellationToken;

        public List<KeyValuePair<string, int>> Failures { get; } = [];

        public void Fail(string href, int statusCode)
        {
            if (Failures.Count < MaxFailuresNamed)
            {
                Failures.Add(new(href, statusCode));
            }
        }
    }
}
