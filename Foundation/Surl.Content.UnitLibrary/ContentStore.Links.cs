using System.Text;
using System.Text.Unicode;
using Surl.Protocol.Abstractions;

namespace Surl.Content;

/// <content>
/// Links a peer makes (ADR-0242): records of the store's own, each an absolute request path, never a
/// link on the host. Following one maps the path again for the same caller, so a link never widens
/// what a caller may read or write.
/// </content>
public sealed partial class ContentStore
{
    /// <summary>The most links a store keeps (ADR-0242 decision 6).</summary>
    public const int MaxPeerLinks = 10_000;

    private const int MaxFollowedLinks = 8;

    internal const int MaxLinkTargetBytes = 4096;

    // Keyed as owners are: by the request path of the link, under the hidden share names' prefix for
    // a caller who may not read the share.
    private readonly Dictionary<string, PeerLink> linksByKey = new(StringComparer.Ordinal);
    private readonly Lock linksGate = new();

    /// <summary>The clock a link's time of making is read from.</summary>
    public TimeProvider LinkClock { get; init; } = TimeProvider.System;

    private bool HasLinks
    {
        get
        {
            lock (linksGate)
            {
                return linksByKey.Count > 0;
            }
        }
    }

    /// <summary>
    /// Makes a link for a peer that asked (an SFTP <c>SYMLINK</c>): a record at
    /// <paramref name="mapping"/>'s path naming <paramref name="target"/> (ADR-0242 decisions 4 and 7).
    /// </summary>
    /// <remarks>
    /// The target is judged as text only, never looked up, so it may dangle. A relative one is read
    /// from the link's own directory. A link made publishes one <see cref="StoreChange.LinkCreated"/>.
    /// </remarks>
    /// <param name="mapping">The mapping of the link's path; a refused one is
    /// <see cref="ContentLinkResult.NoSuchDirectory"/>.</param>
    /// <param name="target">The target as the peer sent it, in UTF-8.</param>
    /// <returns>What became of it.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="mapping"/> is null.</exception>
    public ContentLinkResult CreateLink(ContentPathMapping mapping, ReadOnlySpan<byte> target)
    {
        ArgumentNullException.ThrowIfNull(mapping);
        if (!ExposureOptions.AllowPeerLinks)
        {
            return ContentLinkResult.LinksOff;
        }

        if (!ExposureOptions.AllowUploads)
        {
            return ContentLinkResult.NotPermitted;
        }

        if (!mapping.IsMapped)
        {
            return ContentLinkResult.NoSuchDirectory;
        }

        ContentPathMapping at = mapping.PeerLink ?? mapping;
        return PermitsWrites(at) && !at.IsAnsweredAsAbsent
            ? RecordLink(at, target, at.Caller!.ExchangeId)
            : ContentLinkResult.NotPermitted;
    }

    /// <summary>
    /// Makes a link for a test, so its client has one to read. The test's own change: it needs
    /// neither <see cref="ContentExposureOptions.AllowUploads"/> nor write access to a share, and
    /// works on a store on disk, but is still refused while
    /// <see cref="ContentExposureOptions.AllowPeerLinks"/> is off, and for a target a peer may not
    /// name (ADR-0242 decision 9).
    /// </summary>
    /// <param name="requestPath">Where the link goes, as a request path.</param>
    /// <param name="target">The target, absolute or relative to the link's directory.</param>
    /// <returns>What became of it.</returns>
    /// <exception cref="ArgumentException"><paramref name="requestPath"/> is a path a request may not
    /// name.</exception>
    /// <exception cref="ArgumentNullException"><paramref name="target"/> is null.</exception>
    public ContentLinkResult CreateLinkForTheTest(string requestPath, string target)
    {
        ContentPathMapping mapping = MapForTheTest(requestPath);
        ArgumentNullException.ThrowIfNull(target);
        if (!ExposureOptions.AllowPeerLinks)
        {
            return ContentLinkResult.LinksOff;
        }

        ContentPathMapping at = mapping.PeerLink ?? mapping;
        return at.IsAnsweredAsAbsent
            ? ContentLinkResult.NotPermitted
            : RecordLink(at, Encoding.UTF8.GetBytes(target), exchangeId: null);
    }

    /// <summary>
    /// The request path that names what <paramref name="requestPath"/> names once every peer-made link on the way, the
    /// last segment's too, is followed for <paramref name="caller"/>: for a server that keeps something of its own
    /// about a resource by its path, so that a link and its target share it (ADR-0242 decision 8).
    /// </summary>
    /// <param name="requestPath">A request path, percent-encoded.</param>
    /// <param name="caller">Who asks.</param>
    /// <returns>The percent-encoded path the links led to, a dangling one's too; <paramref name="requestPath"/> itself
    /// when no link is followed, the path is refused, or it passes more links than are followed.</returns>
    /// <exception cref="ArgumentNullException">An argument is null.</exception>
    public string RequestPathThroughPeerLinks(string requestPath, ContentCaller caller)
    {
        ArgumentNullException.ThrowIfNull(requestPath);
        ArgumentNullException.ThrowIfNull(caller);
        return HasLinks ? MapRequestPathForCaller(requestPath, caller).PathThroughPeerLinks ?? requestPath : requestPath;
    }

    /// <summary>
    /// The kept target of the link <paramref name="mapping"/>'s path names, for an SFTP
    /// <c>READLINK</c>.
    /// </summary>
    /// <param name="mapping">A mapping this content store returned.</param>
    /// <returns>The absolute request path; <see langword="null"/> when the path's last segment is no
    /// link, or the path ends in <c>/</c>.</returns>
    /// <exception cref="ArgumentException"><paramref name="mapping"/> is a refusal.</exception>
    public string? ReadPeerLinkTarget(ContentPathMapping mapping)
    {
        RequireLocation(mapping);
        return mapping.PeerLink is { NamesADirectory: false } link ? RecordOf(link)?.Target : null;
    }

    /// <summary>The kept target of the link at <paramref name="requestPath"/>, for a test.</summary>
    /// <param name="requestPath">The link's path, as a request path.</param>
    /// <returns>The absolute request path; <see langword="null"/> when no link is there.</returns>
    /// <exception cref="ArgumentException"><paramref name="requestPath"/> is a path a request may not
    /// name.</exception>
    public string? ReadLinkForTheTest(string requestPath) => ReadPeerLinkTarget(MapForTheTest(requestPath));

    /// <summary>
    /// The link itself at <paramref name="mapping"/>'s path, not its target, for an SFTP
    /// <c>LSTAT</c>.
    /// </summary>
    /// <param name="mapping">A mapping this content store returned.</param>
    /// <returns>An entry with <see cref="ContentDirectoryEntry.IsPeerLink"/> set, of kind
    /// <see cref="ContentEntryKind.None"/>, whose length is the target's in UTF-8 bytes and whose time
    /// is when the link was made; <see langword="null"/> when the path's last segment is no link, or
    /// the path ends in <c>/</c>.</returns>
    /// <exception cref="ArgumentException"><paramref name="mapping"/> is a refusal.</exception>
    public ContentDirectoryEntry? GetPeerLinkStatus(ContentPathMapping mapping)
    {
        RequireLocation(mapping);
        return mapping.PeerLink is { NamesADirectory: false } link ? DescribeLink(Path.GetFileName(link.Location!), link) : null;
    }

    /// <summary>
    /// The links in the directory at a mapped location, dangling ones too, each as
    /// <see cref="GetPeerLinkStatus(ContentPathMapping)"/> describes it, for an SFTP <c>READDIR</c>.
    /// </summary>
    /// <param name="mapping">A mapping this content store returned.</param>
    /// <param name="cancellationToken">Checked before the links are looked at.</param>
    /// <returns>The links in ordinal order of their names; none when the location is no directory or
    /// <see cref="ContentExposureOptions.ListDirectories"/> is off.</returns>
    /// <exception cref="ArgumentException"><paramref name="mapping"/> is a refusal.</exception>
    public IReadOnlyList<ContentDirectoryEntry> ListPeerLinks(ContentPathMapping mapping, CancellationToken cancellationToken)
    {
        RequireLocation(mapping);
        cancellationToken.ThrowIfCancellationRequested();
        return ExposureOptions.ListDirectories ? ListPeerLinksWhateverTheListingSwitchSays(mapping, cancellationToken) : [];
    }

    /// <summary>
    /// <see cref="ListPeerLinks(ContentPathMapping, CancellationToken)"/> even while
    /// <see cref="ContentExposureOptions.ListDirectories"/> is off, for a recursive delete, which has
    /// to remove the dangling links a listing leaves out (a WebDAV collection <c>DELETE</c>).
    /// </summary>
    /// <param name="mapping">A mapping this content store returned.</param>
    /// <param name="cancellationToken">Checked before the links are looked at.</param>
    /// <returns>The links in ordinal order of their names; none when the location is no directory.</returns>
    /// <exception cref="ArgumentException"><paramref name="mapping"/> is a refusal.</exception>
    public IReadOnlyList<ContentDirectoryEntry> ListPeerLinksWhateverTheListingSwitchSays(ContentPathMapping mapping, CancellationToken cancellationToken)
    {
        string location = RequireLocation(mapping);
        cancellationToken.ThrowIfCancellationRequested();
        if (CurrentEntryKind(mapping, location) != ContentEntryKind.Directory)
        {
            return [];
        }

        return [.. LinksIn(mapping, location)
            .Select(link => DescribeLink(link.Name, link.Followed.PeerLink!))
            .OfType<ContentDirectoryEntry>()
            .OrderBy(entry => entry.Name, StringComparer.Ordinal)];
    }

    // A link is listed as its target; a dangling one, or one whose target the caller may not see, is
    // left out (ADR-0242 decision 8).
    private void AddLinkedEntries(List<ContentDirectoryEntry> entries, ContentPathMapping directory, string location)
    {
        foreach ((string name, ContentPathMapping followed) in LinksIn(directory, location))
        {
            if (GetEntryStatus(followed) is { } target)
            {
                entries.Add(new ContentDirectoryEntry(name, target.Kind, target.Length, target.LastModifiedUtc)
                {
                    IsReadOnly = target.IsReadOnly,
                    OwnerId = target.OwnerId,
                    GroupId = target.GroupId,
                    IsPeerLink = true,
                });
            }
        }
    }

    // Every record directly in the directory whose name, mapped for the caller, is a link to it: a
    // hidden or shadowed one is not.
    private IEnumerable<(string Name, ContentPathMapping Followed)> LinksIn(ContentPathMapping directory, string location)
    {
        if (!HasLinks)
        {
            yield break;
        }

        string prefix = OwnedNameOf(directory.Container!, location).TrimEnd('/') + "/";
        string[] segments = SplitLinkPath(prefix);
        foreach (string name in NamesOfLinksUnder(prefix))
        {
            ContentPathMapping followed = MapThroughLinks([.. segments, name], namesADirectory: false, directory.Caller!);
            if (followed.PeerLink is not null)
            {
                yield return (name, followed);
            }
        }
    }

    private HashSet<string> NamesOfLinksUnder(string prefix)
    {
        lock (linksGate)
        {
            return [.. NamesDirectlyUnder(prefix), .. NamesDirectlyUnder(HiddenShareNamesKeyPrefix + prefix)];
        }
    }

    private IEnumerable<string> NamesDirectlyUnder(string keyPrefix) =>
        linksByKey.Keys
            .Where(key => key.StartsWith(keyPrefix, StringComparison.Ordinal) && key.IndexOf('/', keyPrefix.Length) < 0)
            .Select(key => key[keyPrefix.Length..]);

    // Follows each link along the path, starting the mapping again for the same caller. The result
    // remembers the link the asked-for last segment reached, which delete and rename act on.
    private ContentPathMapping MapThroughLinks(string[] segments, bool namesADirectory, ContentCaller caller)
    {
        ContentPathMapping? lastSegmentLink = null;
        bool isAskedLastSegmentAhead = true;
        int followed = 0;
        while (FindFirstLink(segments, caller) is var (index, at, target))
        {
            if (isAskedLastSegmentAhead && index == segments.Length - 1)
            {
                isAskedLastSegmentAhead = false;
                lastSegmentLink = MapSegments(segments, namesADirectory, caller);
            }

            followed++;
            if (followed > MaxFollowedLinks)
            {
                return ContentPathMapping.ReservedOrHidden(at.Location!, at.Container!, caller, at.DeniesWrites).ThroughPeerLink(lastSegmentLink);
            }

            segments = [.. SplitLinkPath(target), .. segments[(index + 1)..]];
        }

        ContentPathMapping reached = MapSegments(segments, namesADirectory, caller);
        return followed == 0 ? reached : reached.ThroughPeerLink(lastSegmentLink, "/" + string.Join('/', segments.Select(Uri.EscapeDataString)));
    }

    private (int Index, ContentPathMapping At, string Target)? FindFirstLink(string[] segments, ContentCaller caller)
    {
        for (int index = 0; index < segments.Length; index++)
        {
            ContentPathMapping at = MapSegments(segments[..(index + 1)], namesADirectory: false, caller);
            if (CountingLinkAt(at) is { } link)
            {
                return (index, at, link.Target);
            }
        }

        return null;
    }

    // A record counts only where nothing real is, at a location the caller may see.
    private PeerLink? CountingLinkAt(ContentPathMapping at) =>
        at.IsMapped && !at.IsAnsweredAsAbsent && at.EntryKind == ContentEntryKind.None ? RecordOf(at) : null;

    private PeerLink? RecordOf(ContentPathMapping at)
    {
        string key = OwnerKeyAt(at, at.Location!);
        lock (linksGate)
        {
            return linksByKey.TryGetValue(key, out PeerLink link) ? link : null;
        }
    }

    private ContentDirectoryEntry? DescribeLink(string name, ContentPathMapping at) =>
        RecordOf(at) is { } link
            ? new ContentDirectoryEntry(name, ContentEntryKind.None, Encoding.UTF8.GetByteCount(link.Target), link.MadeUtc) { IsPeerLink = true }
            : null;

    private ContentLinkResult RecordLink(ContentPathMapping at, ReadOnlySpan<byte> target, long? exchangeId)
    {
        string location = at.Location!;
        ContentLinkResult place = LinkPlaceResult(at, location);
        if (place != ContentLinkResult.Created)
        {
            return place;
        }

        string? kept = ResolveLinkTarget(target, OwnedNameOf(at.Container!, ParentDirectoryOf(location)));
        ContentLinkResult result = AddLink(OwnerKeyAt(at, location), kept);
        if (result == ContentLinkResult.Created)
        {
            eventsAndFaults.PublishChange(StoreChange.LinkCreated, PublishedNameOf(at, location), null, exchangeId: exchangeId);
        }

        return result;
    }

    // Created means nothing about the link's own path refuses it.
    private ContentLinkResult LinkPlaceResult(ContentPathMapping at, string location)
    {
        if (IsContainerRoot(at, location))
        {
            return ContentLinkResult.Exists;
        }

        if (at.NamesADirectory)
        {
            return ContentLinkResult.NotPermitted;
        }

        CreateHiddenShareNamesFolderBeforeAWriteOfAName(at);
        IContentFileSystem fileSystem = FileSystemOf(at);
        if (!IsDirectlyInsideADirectory(fileSystem, location))
        {
            return ContentLinkResult.NoSuchDirectory;
        }

        return fileSystem.GetEntryKind(location) == ContentEntryKind.None ? ContentLinkResult.Created : ContentLinkResult.Exists;
    }

    private ContentLinkResult AddLink(string key, string? target)
    {
        lock (linksGate)
        {
            if (linksByKey.ContainsKey(key))
            {
                return ContentLinkResult.Exists;
            }

            if (target is null)
            {
                return ContentLinkResult.RefusedTarget;
            }

            if (linksByKey.Count >= MaxPeerLinks)
            {
                return ContentLinkResult.TooManyLinks;
            }

            linksByKey.Add(key, new PeerLink(target, LinkClock.GetUtcNow()));
            WriteLinkRecords();
            return ContentLinkResult.Created;
        }
    }

    // ADR-0242 decision 4: ".", ".." and repeated "/" resolved as text; null when the target is one a
    // link may not have.
    private string? ResolveLinkTarget(ReadOnlySpan<byte> utf8, string linkDirectory)
    {
        if (utf8.IsEmpty || !Utf8.IsValid(utf8))
        {
            return null;
        }

        string target = Encoding.UTF8.GetString(utf8);
        List<string> kept = target.StartsWith('/') ? [] : [.. SplitLinkPath(linkDirectory)];
        foreach (string segment in SplitLinkPath(target))
        {
            if (!TryApplyTargetSegment(kept, segment))
            {
                return null;
            }
        }

        string resolved = "/" + string.Join('/', kept);
        return IsKeepableTarget(kept, resolved) ? resolved : null;
    }

    private static bool TryApplyTargetSegment(List<string> kept, string segment)
    {
        if (segment == ".")
        {
            return true;
        }

        if (segment != "..")
        {
            kept.Add(segment);
            return RequestPathSegments.CheckSegment(segment) == ContentPathRefusal.None;
        }

        if (kept.Count == 0)
        {
            return false;
        }

        kept.RemoveAt(kept.Count - 1);
        return true;
    }

    private bool IsKeepableTarget(List<string> segments, string resolved) =>
        (segments.Count == 0 || !segments[0].Equals(ServiceStateFolderName, StringComparison.OrdinalIgnoreCase))
        && (ExposureOptions.ServeDotFiles || !segments.Exists(segment => IsDotFileName(segment)))
        && Encoding.UTF8.GetByteCount(resolved) <= MaxLinkTargetBytes;

    private static string[] SplitLinkPath(string path) => path.Split('/', StringSplitOptions.RemoveEmptyEntries);

    // REMOVE takes the link, never its target (ADR-0242 decision 7).
    private ContentChangeResult RemoveLink(ContentPathMapping link)
    {
        if (!PermitsWrites(link))
        {
            return ContentChangeResult.NotPermitted;
        }

        return link.NamesADirectory ? ContentChangeResult.Absent : ForgetAndPublishLink(link, link.Caller!.ExchangeId);
    }

    private ContentChangeResult ForgetAndPublishLink(ContentPathMapping link, long? exchangeId)
    {
        string location = link.Location!;
        string key = OwnerKeyAt(link, location);
        lock (linksGate)
        {
            if (!linksByKey.Remove(key))
            {
                return ContentChangeResult.Absent;
            }

            WriteLinkRecords();
        }

        eventsAndFaults.PublishChange(StoreChange.Deleted, PublishedNameOf(link, location), null, exchangeId: exchangeId);
        return ContentChangeResult.Done;
    }

    // A link is renamed as a file is, its target unchanged; a link at the destination is an existing
    // entry (ADR-0242 decision 7).
    private ContentChangeResult RenameLink(ContentPathMapping link, ContentPathMapping destination, bool replacingAFile)
    {
        ContentPathMapping at = destination.PeerLink ?? destination;
        if (!PermitsWrites(link) || !PermitsWrites(at))
        {
            return ContentChangeResult.NotPermitted;
        }

        if (link.NamesADirectory)
        {
            return ContentChangeResult.Absent;
        }

        if (destination.PeerLink is not null)
        {
            bool isItself = !at.NamesADirectory && OwnerKeyAt(at, at.Location!) == OwnerKeyAt(link, link.Location!);
            return isItself && replacingAFile ? ContentChangeResult.Done : ContentChangeResult.Exists;
        }

        CreateHiddenShareNamesFolderBeforeAWriteOfAName(at);
        ContentChangeResult refusal = RenameRefusal(ContentEntryKind.File, link, link.Location!, at, at.Location!, replacingAFile);
        return refusal == ContentChangeResult.Done ? MoveLink(link, at) : refusal;
    }

    private ContentChangeResult MoveLink(ContentPathMapping link, ContentPathMapping destination)
    {
        string from = link.Location!;
        string to = destination.Location!;
        IContentFileSystem fileSystem = FileSystemOf(destination);
        if (fileSystem.GetEntryKind(to) == ContentEntryKind.File)
        {
            fileSystem.DeleteFile(to);
            ForgetOwners(OwnerKeyAt(destination, to));
        }

        MoveLinks(OwnerKeyAt(link, from), OwnerKeyAt(destination, to));
        eventsAndFaults.PublishChange(StoreChange.Renamed, PublishedNameOf(destination, to), null, PublishedNameOf(link, from), link.Caller!.ExchangeId);
        return ContentChangeResult.Done;
    }

    // Anything but a link renamed onto a link: the link is in the way.
    private ContentChangeResult RenameOntoALink(ContentPathMapping source, ContentPathMapping link)
    {
        if (!PermitsWrites(source) || !PermitsWrites(link))
        {
            return ContentChangeResult.NotPermitted;
        }

        return CurrentEntryKind(source, source.Location!) == ContentEntryKind.None ? ContentChangeResult.Absent : ContentChangeResult.Exists;
    }

    private bool HasLinksBelow(string key)
    {
        lock (linksGate)
        {
            return linksByKey.Keys.Any(recorded => recorded.StartsWith(key + "/", StringComparison.Ordinal));
        }
    }

    // The links at and below the old name move to the new one, with their targets unchanged.
    private void MoveLinks(string fromKey, string toKey)
    {
        lock (linksGate)
        {
            KeyValuePair<string, PeerLink>[] moving =
            [
                .. linksByKey.Where(link => link.Key == fromKey || link.Key.StartsWith(fromKey + "/", StringComparison.Ordinal)),
            ];
            foreach ((string key, PeerLink link) in moving)
            {
                linksByKey.Remove(key);
                linksByKey[toKey + key[fromKey.Length..]] = link;
            }

            if (moving.Length > 0)
            {
                WriteLinkRecords();
            }
        }
    }

    private Dictionary<string, PeerLink> CaptureLinks()
    {
        lock (linksGate)
        {
            return new Dictionary<string, PeerLink>(linksByKey, StringComparer.Ordinal);
        }
    }

    private void ReplaceLinks(IReadOnlyDictionary<string, PeerLink> links)
    {
        lock (linksGate)
        {
            linksByKey.Clear();
            foreach ((string key, PeerLink link) in links)
            {
                linksByKey.Add(key, link);
            }

            WriteLinkRecords();
        }
    }

    /// <summary>A kept link's absolute target and when it was made.</summary>
    internal readonly record struct PeerLink(string Target, DateTimeOffset MadeUtc);
}
