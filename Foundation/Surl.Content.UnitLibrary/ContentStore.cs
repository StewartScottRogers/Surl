using Surl.Protocol.Abstractions;

namespace Surl.Content;

/// <summary>
/// The content store: the served root, and the rules that map a request path onto a location
/// inside it without ever escaping it.
/// </summary>
/// <remarks>
/// <para>
/// <see cref="MapRequestPath(string)"/> takes the path component of a request, still
/// percent-encoded and without its query. It must start with <c>/</c>; it is split on
/// <c>/</c>, and each segment is percent-decoded as UTF-8 and checked on its own, so an
/// encoded <c>%2F</c> or <c>%5C</c> can never become a separator. One trailing <c>/</c> is
/// allowed; any other empty segment is refused, which refuses <c>//server/share</c>.
/// </para>
/// <para>
/// A trailing <c>/</c> names a directory. Upstream curl sends <c>/file.txt/</c> as written,
/// so when a file is at that location it maps with <see cref="ContentPathMapping.EntryKind"/>
/// <see cref="ContentEntryKind.None"/>, answered exactly as a path that does not exist, as a
/// POSIX file system refuses it with <c>ENOTDIR</c>; every later look at the mapping answers a
/// file there the same way, and an upload to it is
/// <see cref="ContentUploadResult.NotPermitted"/> (ADR-0018). A directory answers with or
/// without the trailing <c>/</c>.
/// </para>
/// <para>
/// Every dot segment is refused, including one that would stay inside the root such as
/// <c>/a/../b</c>. Upstream curl removes dot segments before it sends a request, so a raw or
/// percent-encoded <c>..</c> reaches Surl only when the client asked for it on purpose
/// (<c>--path-as-is</c>, or an encoding curl does not normalise); refusing it outright keeps
/// the rule one line long and leaves nothing to get wrong about where a <c>..</c> lands.
/// </para>
/// <para>
/// A decoded segment is also refused when it holds <c>/</c>, <c>\</c>, <c>:</c> (a drive
/// letter or an alternate data stream) or a control character, ends in <c>.</c> or a space
/// (which Windows strips), or is a Windows device name such as <c>CON</c> or <c>NUL</c>. These
/// rules apply on every platform, so a request is answered the same way wherever Surl runs.
/// </para>
/// <para>
/// A well-formed path is joined to the served root and resolved through
/// <see cref="IContentFileSystem.ResolveFinalPath(string)"/>; if a symbolic link along it
/// finally lands outside the root, itself resolved the same way, the path is refused. The
/// comparison is ordinal, so the seam must spell the root the same way in every path it
/// returns; a different spelling is refused, never let through. Mapping never opens anything:
/// the seam is asked only where a path resolves and what is there.
/// </para>
/// <para>
/// For a mapped location, <see cref="GetEntryKind(ContentPathMapping)"/> reports a file, a
/// directory or nothing; <see cref="GetFileStatus(ContentPathMapping)"/> reports a file's
/// length and UTC modification time; and
/// <see cref="CopyFileBytesAsync(ContentPathMapping, ContentByteRange, Stream, CancellationToken)"/>
/// copies the whole file or a <see cref="ContentByteRange"/> of it to a destination stream;
/// <see cref="ListDirectory(ContentPathMapping, CancellationToken)"/> lists a directory's
/// entries in ordinal order of their names; and
/// <see cref="WriteUploadAsync(ContentPathMapping, Stream, CancellationToken)"/> writes an
/// upload, within <see cref="ContentExposureOptions.MaxUploadBytes"/>, and
/// <see cref="AppendUploadAsync(ContentPathMapping, Stream, CancellationToken)"/> appends one;
/// <see cref="DeleteFile(ContentPathMapping)"/>,
/// <see cref="RenameEntry(ContentPathMapping, ContentPathMapping)"/>,
/// <see cref="CreateDirectory(ContentPathMapping)"/> and
/// <see cref="RemoveEmptyDirectory(ContentPathMapping)"/> change the root's entries, each
/// answering a <see cref="ContentChangeResult"/>, and each needing
/// <see cref="ContentExposureOptions.AllowUploads"/> as every write does. Every look, every
/// read and every write goes through the seam.
/// </para>
/// <para>
/// <see cref="ExposureOptions"/> apply ADR-0006 section 2 for every protocol server: a
/// dot-file, a path through a symbolic link that is not followed, and a listing that is off
/// are all answered exactly as a path that does not exist; an upload that is off is
/// <see cref="ContentUploadResult.NotPermitted"/>.
/// </para>
/// <para>
/// The <c>.surl</c> folder at the top of the served root holds Surl's own service state, and
/// is never served, whatever the exposure options say (ADR-0031 decision 5). A path whose
/// first segment is <c>.surl</c>, compared ignoring case on every platform, is answered
/// exactly as a path that does not exist, and an upload to it is
/// <see cref="ContentUploadResult.NotPermitted"/>; so is a path whose symbolic links finally
/// resolve into that folder. A listing of the root leaves it out. Only the whole first segment
/// is reserved: <c>/.surlx</c>, <c>/.surl-upload-</c>... and <c>/sub/.surl</c> are ordinary
/// dot-files.
/// </para>
/// <para>
/// To a caller who may not read a share, the share's name is a root name like any other that
/// holds nothing of the share's or of the root's: reads, listings and writes at it and below it
/// answer exactly as at a name that is not there, and what such callers write is kept in
/// <c>/.surl/hidden-share-names</c>, which they all share and no caller who reads the share sees
/// (ADR-0194).
/// </para>
/// </remarks>
public sealed partial class ContentStore
{
    private const int CopyBufferSize = 81920;

    internal const string ServiceStateFolderName = ".surl";

    internal const string HiddenShareNamesFolderName = "hidden-share-names";

    private readonly ContentContainer rootContainer;
    private readonly HiddenShareNamesFolderWatch hiddenFolderWatch;

    // Where the names of shares lead for the callers who may not read them (ADR-0194).
    private readonly ContentContainer hiddenShareNames;

    private readonly ContentStoreEventsAndFaults eventsAndFaults;

    private readonly Dictionary<string, (ContentShare Share, ContentContainer Container)> sharesByName = new(StringComparer.Ordinal);
    private readonly HashSet<string> shareNamesIgnoringCase = new(StringComparer.OrdinalIgnoreCase);

    private readonly Dictionary<string, ContentBucket> bucketsByName = new(StringComparer.Ordinal);

    /// <summary>
    /// Creates a content store that serves <paramref name="servedRoot"/>, exposing what
    /// <paramref name="exposureOptions"/> allow, with no share and no bucket.
    /// </summary>
    /// <param name="servedRoot">The full path of the directory being served.</param>
    /// <param name="fileSystem">The seam every look at the served root goes through.</param>
    /// <param name="exposureOptions">What the store exposes and the largest upload it accepts;
    /// <c>new ContentExposureOptions()</c> is ADR-0006's defaults.</param>
    /// <exception cref="ArgumentException"><paramref name="servedRoot"/> is empty, or is
    /// relative to the current directory (see <see cref="ServedRoot"/>).</exception>
    public ContentStore(string servedRoot, IContentFileSystem fileSystem, ContentExposureOptions exposureOptions)
        : this(servedRoot, fileSystem, exposureOptions, [], [])
    {
    }

    /// <summary>
    /// Creates a content store that serves <paramref name="servedRoot"/> and, as top-level folders
    /// beside its own entries, <paramref name="shares"/>, and maps <paramref name="buckets"/> for
    /// the object-storage servers (ADR-0102 decisions 2.1 and 2.4).
    /// </summary>
    /// <param name="servedRoot">The full path of the directory being served.</param>
    /// <param name="fileSystem">The seam every look at the served root goes through.</param>
    /// <param name="exposureOptions">What the store exposes and the largest upload it accepts, in
    /// the root and in every share.</param>
    /// <param name="shares">The named shares; empty serves the one root.</param>
    /// <param name="buckets">The bucket names mapped onto content paths; may be empty.</param>
    /// <param name="events">Where every change the store makes is published as a
    /// <see cref="StoreChangedEvent"/> (ADR-0124 decision 1, ADR-0129);
    /// <see langword="null"/> publishes nothing.</param>
    /// <param name="faults">The fault plan asked at every upload's
    /// <see cref="FaultStage.StoreWrite"/> point for an out-of-space rule (ADR-0124 decision 4);
    /// <see langword="null"/> finds none.</param>
    /// <param name="sweepClock">When given, the constructor first calls
    /// <see cref="RemoveAbandonedUploadFiles(TimeProvider)"/> with it (ADR-0150); <see langword="null"/> sweeps nothing.</param>
    /// <exception cref="ArgumentException"><paramref name="servedRoot"/> is empty or relative to
    /// the current directory, or two shares or two buckets share a name.</exception>
    public ContentStore(
        string servedRoot,
        IContentFileSystem fileSystem,
        ContentExposureOptions exposureOptions,
        IReadOnlyList<ContentShare> shares,
        IReadOnlyList<ContentBucket> buckets,
        ISurlEventPublisher? events = null,
        IFaultPlan? faults = null,
        TimeProvider? sweepClock = null)
    {
        ThrowUnlessIndependentOfTheCurrentDirectory(servedRoot, nameof(servedRoot));
        ArgumentNullException.ThrowIfNull(fileSystem);
        ArgumentNullException.ThrowIfNull(exposureOptions);
        ArgumentNullException.ThrowIfNull(shares);
        ArgumentNullException.ThrowIfNull(buckets);
        ServedRoot = servedRoot;
        ExposureOptions = exposureOptions;
        eventsAndFaults = new ContentStoreEventsAndFaults(events, faults);
        rootContainer = new ContentContainer(servedRoot, fileSystem, isReadOnly: false, publishedPrefix: string.Empty);
        hiddenShareNames = new ContentContainer(
            Path.Join(servedRoot, ServiceStateFolderName, HiddenShareNamesFolderName),
            fileSystem,
            isReadOnly: false,
            publishedPrefix: string.Empty,
            renameBoundary: rootContainer);
        hiddenFolderWatch = new HiddenShareNamesFolderWatch(fileSystem, servedRoot, hiddenShareNames.Root);
        foreach (ContentShare share in shares)
        {
            ArgumentNullException.ThrowIfNull(share, nameof(shares));
            if (!sharesByName.TryAdd(share.Name, (share, new ContentContainer(share.Path, share.FileSystem, share.IsReadOnly, "/" + share.Name))))
            {
                throw new ArgumentException($"Two shares are named {share.Name}.", nameof(shares));
            }

            shareNamesIgnoringCase.Add(share.Name);
        }

        foreach (ContentBucket bucket in buckets)
        {
            ArgumentNullException.ThrowIfNull(bucket, nameof(buckets));
            if (!bucketsByName.TryAdd(bucket.Name, bucket))
            {
                throw new ArgumentException($"Two buckets are named {bucket.Name}.", nameof(buckets));
            }
        }

        Shares = [.. shares];
        Buckets = [.. buckets];
        if (sweepClock is not null)
        {
            RemoveAbandonedUploadFiles(sweepClock);
        }

        configuredContents = CaptureInMemoryContents();
    }

    /// <summary>
    /// The named shares, in the order given.
    /// </summary>
    public IReadOnlyList<ContentShare> Shares { get; }

    /// <summary>
    /// The bucket names mapped onto content paths, in the order given.
    /// </summary>
    public IReadOnlyList<ContentBucket> Buckets { get; }

    /// <summary>
    /// What the store exposes and the largest upload it accepts.
    /// </summary>
    public ContentExposureOptions ExposureOptions { get; }

    /// <summary>
    /// The full path of the directory being served.
    /// </summary>
    /// <remarks>
    /// The constructor refuses, with <see cref="ArgumentException"/>, a root whose meaning
    /// depends on the current directory: a relative path such as <c>srv</c>, and on Windows a
    /// drive-relative one such as <c>C:</c> or <c>C:srv</c>. It accepts a fully qualified path
    /// and a path that starts with a directory separator, such as <c>/srv/www</c>, which on
    /// Windows is rooted on the current drive; the root is kept as given, never rewritten
    /// (ADR-0018).
    /// </remarks>
    public string ServedRoot { get; }

    /// <summary>
    /// Maps a request path onto a location inside the served root, or refuses it.
    /// </summary>
    /// <param name="requestPath">The path component of the request, still percent-encoded.</param>
    /// <returns>The resolved location inside the root and what is there, or the refusal and
    /// its reason. A refusal is a result, never an exception.</returns>
    /// <remarks>
    /// A lookup that names no scheme sees only the shares open to every scheme; a share limited
    /// by <see cref="ContentShare.Schemes"/> is missing to it. It names no caller either, so it is
    /// answered as an anonymous caller is: a share with <see cref="ContentShare.Grants"/> reaches
    /// it only through <see cref="ContentShare.EveryoneMember"/>. Bucket names are not read.
    /// </remarks>
    public ContentPathMapping MapRequestPath(string requestPath) =>
        Map(requestPath, ContentCaller.AnonymousOn(null), readsBucketNames: false);

    /// <summary>
    /// Maps a request path, made by the server for <paramref name="scheme"/>, onto a location
    /// inside the served root or the share its first segment names, or refuses it.
    /// </summary>
    /// <remarks>
    /// A first segment naming a share the scheme sees maps the rest of the path inside the share,
    /// with every rule of the root. A first segment naming a share the scheme does not see maps
    /// as a root name that holds nothing of the share's or of the root's, so a peer cannot learn
    /// that the share exists, and the root entry of that name stays unreachable (ADR-0102
    /// decisions 2.1 and 2.3; ADR-0194). Bucket names are not read.
    /// The lookup names no caller, so it is answered as an anonymous caller on the scheme is
    /// (<see cref="MapRequestPathForCaller(string, ContentCaller)"/>): with no
    /// <see cref="ContentShare.Grants"/> configured, exactly as before share access existed.
    /// </remarks>
    /// <param name="requestPath">The path component of the request, still percent-encoded.</param>
    /// <param name="scheme">The calling server's scheme, such as <c>ftp</c>.</param>
    /// <returns>The resolved location and what is there, or the refusal and its reason.</returns>
    /// <exception cref="ArgumentException"><paramref name="scheme"/> is empty.</exception>
    public ContentPathMapping MapRequestPathForScheme(string requestPath, string scheme)
    {
        ArgumentException.ThrowIfNullOrEmpty(scheme);
        return Map(requestPath, ContentCaller.AnonymousOn(scheme), readsBucketNames: false);
    }

    /// <summary>
    /// Maps a request path, made by <paramref name="caller"/>, onto a location inside the served
    /// root or the share its first segment names, or refuses it, applying the share's access
    /// (ADR-0102 decisions 2.2 and 2.3).
    /// </summary>
    /// <remarks>
    /// A share the caller's scheme does not see, or one whose <see cref="ContentShare.Grants"/>
    /// give the caller nothing, is answered as a name that does not exist - for every read and
    /// every write, so a peer cannot learn that the share or anything in it exists; what such a
    /// caller writes there is kept apart from the share and from the root (ADR-0194). In a share the
    /// caller may only read (<see cref="ContentShareAccess.Read"/>), every write through the
    /// mapping is not permitted, as in a <c>readonly</c> share. A write always also needs
    /// <see cref="ContentExposureOptions.AllowUploads"/>. The root has no access rows. Bucket
    /// names are not read.
    /// </remarks>
    /// <param name="requestPath">The path component of the request, still percent-encoded.</param>
    /// <param name="caller">Who asks, and on which scheme.</param>
    /// <returns>The resolved location and what is there, or the refusal and its reason.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="caller"/> is null.</exception>
    public ContentPathMapping MapRequestPathForCaller(string requestPath, ContentCaller caller)
    {
        ArgumentNullException.ThrowIfNull(caller);
        return Map(requestPath, caller, readsBucketNames: false);
    }

    /// <summary>
    /// Maps an object-storage request path, made by <paramref name="caller"/>, whose first segment
    /// is a bucket, as <see cref="MapBucketRequestPath(string, string)"/> maps it, applying the
    /// access of the share the mapped path lies in as
    /// <see cref="MapRequestPathForCaller(string, ContentCaller)"/> does (ADR-0102 decision 2.4).
    /// </summary>
    /// <param name="requestPath">The path component of the request, still percent-encoded.</param>
    /// <param name="caller">Who asks, and on which scheme.</param>
    /// <returns>The resolved location and what is there, or the refusal and its reason.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="caller"/> is null.</exception>
    public ContentPathMapping MapBucketRequestPathForCaller(string requestPath, ContentCaller caller)
    {
        ArgumentNullException.ThrowIfNull(caller);
        return Map(requestPath, caller, readsBucketNames: true);
    }

    /// <summary>
    /// Maps an object-storage request path, made by the server for <paramref name="scheme"/>,
    /// whose first segment is a bucket: a configured bucket name is replaced by its content path,
    /// then the path maps as <see cref="MapRequestPathForScheme(string, string)"/> maps it.
    /// </summary>
    /// <remarks>
    /// A bucket name shadows a top-level folder of the same name for the object-storage servers
    /// (ADR-0102 decision 2.4). A first segment that names no bucket maps as it is.
    /// </remarks>
    /// <param name="requestPath">The path component of the request, still percent-encoded.</param>
    /// <param name="scheme">The calling server's scheme, such as <c>s3</c>.</param>
    /// <returns>The resolved location and what is there, or the refusal and its reason.</returns>
    /// <exception cref="ArgumentException"><paramref name="scheme"/> is empty.</exception>
    public ContentPathMapping MapBucketRequestPath(string requestPath, string scheme)
    {
        ArgumentException.ThrowIfNullOrEmpty(scheme);
        return Map(requestPath, ContentCaller.AnonymousOn(scheme), readsBucketNames: true);
    }

    /// <summary>
    /// The key the <see cref="ObjectMetadataIndex"/> of the served root keeps the object at
    /// <paramref name="path"/> under, as <paramref name="caller"/> reaches it.
    /// </summary>
    /// <remarks>
    /// A path whose first segment names no share is its own key. To a caller who may not read the
    /// share it names, the object lies under <c>.surl/hidden-share-names</c>, and so does its key:
    /// <c>.surl/hidden-share-names/</c> and the path, which is neither the key of the root's entry
    /// of that name nor one of the share's files, which have none (ADR-0194, Amendment 1).
    /// </remarks>
    /// <param name="path">The object's path as a request names it, decoded, with no leading
    /// <c>/</c> and a bucket name already replaced by its content path.</param>
    /// <param name="caller">Who asks, and on which scheme.</param>
    /// <returns>The key; <see langword="null"/> for a path in a share the caller may read, which
    /// lies outside the served root the index keys, for a path
    /// <see cref="ObjectMetadataIndex.IsValidKey"/> refuses, and for one too long to keep under
    /// the hidden share names.</returns>
    /// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
    public string? ObjectMetadataKeyFor(string path, ContentCaller caller)
    {
        ArgumentNullException.ThrowIfNull(path);
        ArgumentNullException.ThrowIfNull(caller);
        if (!ObjectMetadataIndex.IsValidKey(path))
        {
            return null;
        }

        if (!sharesByName.TryGetValue(path.Split('/')[0], out var named))
        {
            return path;
        }

        return AccessOf(named.Share, caller) is null ? ObjectMetadataIndex.HiddenShareNameKeyOf(path) : null;
    }

    /// <summary>
    /// The object metadata key of what <paramref name="mapping"/> reaches: <paramref name="namedKey"/>,
    /// the key of the path the client named, unless a peer-made link was followed to get there, when
    /// it is the target's, so a link to a file answers as that file (ADR-0242 decision 8).
    /// </summary>
    /// <param name="mapping">A mapping this content store returned.</param>
    /// <param name="namedKey">The key <see cref="ObjectMetadataKeyFor"/> gave the named path.</param>
    /// <returns>The key; <see langword="null"/> when the index does not key the location, as for one
    /// in a share the caller may read.</returns>
    /// <exception cref="ArgumentException"><paramref name="mapping"/> is a refusal.</exception>
    public string? ObjectMetadataKeyAfterLinks(ContentPathMapping mapping, string? namedKey)
    {
        string location = RequireLocation(mapping);
        if (!mapping.FollowedPeerLink)
        {
            return namedKey;
        }

        ContentContainer container = mapping.Container!;
        if (container != rootContainer && container != hiddenShareNames)
        {
            return null;
        }

        string path = OwnedNameOf(container, location).TrimStart('/');
        if (!ObjectMetadataIndex.IsValidKey(path))
        {
            return null;
        }

        return container == rootContainer ? path : ObjectMetadataIndex.HiddenShareNameKeyOf(path);
    }

    private ContentPathMapping Map(string requestPath, ContentCaller caller, bool readsBucketNames)
    {
        ArgumentNullException.ThrowIfNull(requestPath);
        ContentPathRefusal refusal = RequestPathSegments.Split(requestPath, out string[] segments);
        if (refusal != ContentPathRefusal.None)
        {
            return ContentPathMapping.Refused(refusal);
        }

        if (readsBucketNames && segments.Length > 0 && bucketsByName.TryGetValue(segments[0], out ContentBucket? bucket))
        {
            segments = [.. bucket.ContentPathSegments, .. segments[1..]];
        }

        bool namesADirectory = requestPath.EndsWith('/');
        return HasLinks
            ? MapThroughLinks(segments, namesADirectory, caller)
            : MapSegments(segments, namesADirectory, caller);
    }

    private ContentPathMapping MapSegments(string[] segments, bool namesADirectory, ContentCaller caller)
    {
        if (segments.Length == 0)
        {
            return MapInside(rootContainer, segments, namesADirectory, caller, deniesWrites: false);
        }

        if (!sharesByName.TryGetValue(segments[0], out var named))
        {
            // BL-2220, ADR-0197: a name that differs from a share's only in case is no more there than
            // any other name, on every disk, so a case-insensitive one never reads the root entry the
            // share shadows.
            return MapInside(
                shareNamesIgnoringCase.Contains(segments[0]) ? hiddenShareNames : rootContainer,
                segments,
                namesADirectory,
                caller,
                deniesWrites: false);
        }

        ContentShareAccess? access = AccessOf(named.Share, caller);
        return access is not null
            ? MapInside(named.Container, segments[1..], namesADirectory, caller, deniesWrites: access == ContentShareAccess.Read)
            : MapInside(hiddenShareNames, segments, namesADirectory, caller, deniesWrites: false);
    }

    // ADR-0102 decisions 2.1 to 2.3: a share the scheme does not see is no more there than one the
    // caller has no grant in.
    // The test seeding the store reaches every share, whatever its schemes and grants say.
    private static ContentShareAccess? AccessOf(ContentShare share, ContentCaller caller) =>
        ReferenceEquals(caller, TheTest) ? ContentShareAccess.ReadWrite
        : share.IsVisibleTo(caller.Scheme) ? share.AccessFor(caller) : null;

    private ContentPathMapping MapInside(ContentContainer container, string[] segments, bool namesADirectory, ContentCaller caller, bool deniesWrites)
    {
        IContentFileSystem fileSystem = container.FileSystem;
        string resolvedRoot = container.ResolvedRoot;
        string resolved = fileSystem.ResolveFinalPath(Path.Join([container.Root, .. segments]));
        if (!IsInsideOrAt(resolved, resolvedRoot))
        {
            return ContentPathMapping.Refused(ContentPathRefusal.ResolvesOutsideRoot);
        }

        string unresolved = Path.Join([resolvedRoot, .. segments]);
        if (IsInServiceStateFolder(resolved, unresolved, resolvedRoot)
            || IsHiddenByExposureOptions(segments, resolved, unresolved))
        {
            return ContentPathMapping.ReservedOrHidden(unresolved, container, caller, deniesWrites);
        }

        return ContentPathMapping.Mapped(
            resolved,
            EntryKindAnswering(namesADirectory, fileSystem.GetEntryKind(resolved)),
            namesADirectory,
            container,
            caller,
            deniesWrites);
    }

    /// <summary>
    /// Asks the file-system seam, now, what is at a mapped location.
    /// </summary>
    /// <param name="mapping">A mapping this content store returned with
    /// <see cref="ContentPathMapping.IsMapped"/> set.</param>
    /// <returns>A file, a directory, or nothing; nothing, without asking, when the exposure
    /// options hide the location.</returns>
    /// <exception cref="ArgumentException"><paramref name="mapping"/> is a refusal.</exception>
    public ContentEntryKind GetEntryKind(ContentPathMapping mapping) =>
        CurrentEntryKind(mapping, RequireLocation(mapping));

    /// <summary>
    /// Reports the length and last modification time of the file at a mapped location.
    /// </summary>
    /// <param name="mapping">A mapping this content store returned with
    /// <see cref="ContentPathMapping.IsMapped"/> set.</param>
    /// <returns>The file's status; <see langword="null"/> when the location is a directory
    /// or holds nothing.</returns>
    /// <exception cref="ArgumentException"><paramref name="mapping"/> is a refusal.</exception>
    public ContentFileStatus? GetFileStatus(ContentPathMapping mapping)
    {
        string location = RequireLocation(mapping);
        if (CurrentEntryKind(mapping, location) != ContentEntryKind.File)
        {
            return null;
        }

        IContentFileSystem fileSystem = FileSystemOf(mapping);
        Ownership ownership = OwnershipAt(mapping.Container!, location);
        return new ContentFileStatus(
            fileSystem.GetFileLength(location),
            fileSystem.GetLastWriteTimeUtc(location).ToUniversalTime())
        {
            IsReadOnly = fileSystem.IsReadOnlyFile(location),
            OwnerId = ownership.OwnerId,
            GroupId = ownership.GroupId,
        };
    }

    /// <summary>
    /// Reports the kind, a file's length and the last write time of the file or directory at a
    /// mapped location.
    /// </summary>
    /// <param name="mapping">A mapping this content store returned with
    /// <see cref="ContentPathMapping.IsMapped"/> set.</param>
    /// <returns>The entry's status; <see langword="null"/> when the location holds nothing, is
    /// hidden by the exposure options, or is a file asked for with a trailing <c>/</c>.</returns>
    /// <exception cref="ArgumentException"><paramref name="mapping"/> is a refusal.</exception>
    public ContentEntryStatus? GetEntryStatus(ContentPathMapping mapping)
    {
        string location = RequireLocation(mapping);
        IContentFileSystem fileSystem = FileSystemOf(mapping);
        ContentEntryStatus? status = CurrentEntryKind(mapping, location) switch
        {
            ContentEntryKind.File => new ContentEntryStatus(
                ContentEntryKind.File,
                fileSystem.GetFileLength(location),
                fileSystem.GetLastWriteTimeUtc(location).ToUniversalTime())
            {
                IsReadOnly = fileSystem.IsReadOnlyFile(location),
            },
            ContentEntryKind.Directory => new ContentEntryStatus(
                ContentEntryKind.Directory,
                null,
                fileSystem.GetLastWriteTimeUtc(location).ToUniversalTime()),
            _ => null,
        };
        if (status is null)
        {
            return null;
        }

        Ownership ownership = OwnershipAt(mapping.Container!, location);
        return status with { OwnerId = ownership.OwnerId, GroupId = ownership.GroupId };
    }

    /// <summary>
    /// Copies the bytes of <paramref name="range"/> from the file at a mapped location to
    /// <paramref name="destination"/>, reading and writing asynchronously.
    /// </summary>
    /// <remarks>
    /// The read is a copy to a destination rather than a returned stream, so the file is
    /// opened and closed here and a caller cannot leak it. A protocol server selects the range
    /// first, from <see cref="GetFileStatus(ContentPathMapping)"/>, so it can announce the
    /// length before any byte is written. If the file shrank since, the copy stops at its
    /// end, and the count returned is less than <see cref="ContentByteRange.ByteCount"/>.
    /// </remarks>
    /// <param name="mapping">A mapping this content store returned with
    /// <see cref="ContentPathMapping.IsMapped"/> set, for a file.</param>
    /// <param name="range">A satisfiable range, from <see cref="ContentByteRange.WholeFile(long)"/>
    /// or <see cref="ContentByteRange.Select(long, long, long)"/>.</param>
    /// <param name="destination">Where the bytes are written.</param>
    /// <param name="cancellationToken">Checked before the file is opened and before every
    /// read; cancellation throws <see cref="OperationCanceledException"/>.</param>
    /// <returns>How many bytes were copied.</returns>
    /// <exception cref="ArgumentException"><paramref name="mapping"/> is a refusal, or
    /// <paramref name="range"/> is unsatisfiable.</exception>
    /// <exception cref="FileNotFoundException">The exposure options hide the location, or the
    /// request path ended in <c>/</c>, so it is answered as a file that does not exist.</exception>
    public async Task<long> CopyFileBytesAsync(
        ContentPathMapping mapping,
        ContentByteRange range,
        Stream destination,
        CancellationToken cancellationToken)
    {
        string location = RequireLocation(mapping);
        ArgumentNullException.ThrowIfNull(range);
        ArgumentNullException.ThrowIfNull(destination);
        if (!range.IsSatisfiable)
        {
            throw new ArgumentException("An unsatisfiable range has no bytes to copy.", nameof(range));
        }

        if (mapping.IsAnsweredAsAbsent || mapping.NamesADirectory)
        {
            throw new FileNotFoundException("Nothing is served at the mapped location.");
        }

        cancellationToken.ThrowIfCancellationRequested();
        await using Stream source = FileSystemOf(mapping).OpenFileForAsyncRead(location);
        source.Position = range.FirstByte;
        return await CopyAtMostAsync(source, destination, range.ByteCount, cancellationToken);
    }

    /// <summary>
    /// Lists the entries of the directory at a mapped location.
    /// </summary>
    /// <remarks>
    /// <para>
    /// Each entry carries its name, whether it is a file or a directory, a file's length and
    /// its UTC modification time. Entries are in ordinal order of their names (UTF-16 code
    /// unit by code unit, case-sensitive), so a listing reads the same on Windows, Linux and
    /// macOS whatever order the file system returns them in.
    /// </para>
    /// <para>
    /// An entry is left out when its name is one <see cref="MapRequestPath(string)"/> would
    /// refuse as a segment (so every listed name can be asked for), when it is a symbolic
    /// link whose final target resolves outside the served root, or when nothing is there
    /// by the time it is looked at (a dangling link, or an entry deleted meanwhile). A link
    /// whose final target is inside the root is listed under its own name, with its
    /// target's kind, length and modification time.
    /// </para>
    /// <para>
    /// The <see cref="ExposureOptions"/> apply too. When
    /// <see cref="ContentExposureOptions.ListDirectories"/> is off, every listing is answered
    /// as absent: <see cref="ContentDirectoryListing.LocationKind"/> is
    /// <see cref="ContentEntryKind.None"/>, as for a path that does not exist, and the seam is
    /// not asked. A dot-file is left out unless
    /// <see cref="ContentExposureOptions.ServeDotFiles"/> is on, and a symbolic link inside the
    /// root unless <see cref="ContentExposureOptions.FollowSymbolicLinks"/> is on.
    /// </para>
    /// <para>
    /// Protocol-neutral: no listing format is produced here; each protocol server formats
    /// the entries its own way.
    /// </para>
    /// </remarks>
    /// <param name="mapping">A mapping this content store returned with
    /// <see cref="ContentPathMapping.IsMapped"/> set.</param>
    /// <param name="cancellationToken">Checked before the directory is read and before every
    /// entry; cancellation throws <see cref="OperationCanceledException"/>.</param>
    /// <returns>The directory's entries; when the location is a file or holds nothing, a
    /// result with <see cref="ContentDirectoryListing.IsListed"/> clear and
    /// <see cref="ContentDirectoryListing.LocationKind"/> saying which.</returns>
    /// <exception cref="ArgumentException"><paramref name="mapping"/> is a refusal.</exception>
    public ContentDirectoryListing ListDirectory(ContentPathMapping mapping, CancellationToken cancellationToken)
    {
        string location = RequireLocation(mapping);
        cancellationToken.ThrowIfCancellationRequested();
        if (!ExposureOptions.ListDirectories)
        {
            return ContentDirectoryListing.NotADirectory(ContentEntryKind.None);
        }

        return ListEntriesAt(mapping, location, cancellationToken);
    }

    /// <summary>
    /// Lists the entries of the directory at a mapped location whatever
    /// <see cref="ContentExposureOptions.ListDirectories"/> says, for a protocol's own lookup
    /// that is not a directory listing, such as DICT's <c>MATCH</c> (ADR-0011, section 4).
    /// </summary>
    /// <remarks>
    /// Every rule of <see cref="ListDirectory"/> but the listing switch applies: a dot-file is
    /// left out unless <see cref="ContentExposureOptions.ServeDotFiles"/> is on, a symbolic
    /// link inside the root unless <see cref="ContentExposureOptions.FollowSymbolicLinks"/> is
    /// on, and a link out of the root always.
    /// </remarks>
    /// <param name="mapping">A mapping this content store returned with
    /// <see cref="ContentPathMapping.IsMapped"/> set.</param>
    /// <param name="cancellationToken">Checked before the directory is read and before every
    /// entry; cancellation throws <see cref="OperationCanceledException"/>.</param>
    /// <returns>The directory's entries; when the location is a file or holds nothing, a
    /// result with <see cref="ContentDirectoryListing.IsListed"/> clear and
    /// <see cref="ContentDirectoryListing.LocationKind"/> saying which.</returns>
    /// <exception cref="ArgumentException"><paramref name="mapping"/> is a refusal.</exception>
    public ContentDirectoryListing ListDirectoryWhateverTheListingSwitchSays(ContentPathMapping mapping, CancellationToken cancellationToken)
    {
        string location = RequireLocation(mapping);
        cancellationToken.ThrowIfCancellationRequested();
        return ListEntriesAt(mapping, location, cancellationToken);
    }

    private ContentDirectoryListing ListEntriesAt(ContentPathMapping mapping, string location, CancellationToken cancellationToken)
    {
        ContentEntryKind locationKind = CurrentEntryKind(mapping, location);
        if (locationKind != ContentEntryKind.Directory)
        {
            return ContentDirectoryListing.NotADirectory(locationKind);
        }

        ContentContainer container = mapping.Container!;
        string resolvedRoot = container.ResolvedRoot;
        var entries = new List<ContentDirectoryEntry>();
        foreach (string name in container.FileSystem.EnumerateDirectoryEntryNames(location))
        {
            cancellationToken.ThrowIfCancellationRequested();
            ContentDirectoryEntry? entry = DescribeDirectoryEntry(container, location, name, resolvedRoot);
            if (entry is not null)
            {
                entries.Add(entry);
            }
        }

        if (container == rootContainer && IsSamePath(location, resolvedRoot))
        {
            ListSharesInPlaceOfTheirNamesakes(entries, mapping.Caller!);
        }

        AddLinkedEntries(entries, mapping, location);
        entries.Sort((left, right) => string.CompareOrdinal(left.Name, right.Name));
        return ContentDirectoryListing.Listed(entries);
    }

    // ADR-0102 decisions 2.1 and 2.2: a share shadows the root entry of its name for every scheme,
    // and the root's listing shows each share the caller may read, on a scheme that sees it, as a
    // directory beside the root's own entries. Under the name of a share the caller may not read it
    // shows what such callers wrote there, if anything (ADR-0194).
    private void ListSharesInPlaceOfTheirNamesakes(List<ContentDirectoryEntry> entries, ContentCaller caller)
    {
        entries.RemoveAll(entry => sharesByName.ContainsKey(entry.Name));
        foreach ((ContentShare share, ContentContainer container) in sharesByName.Values)
        {
            ContentDirectoryEntry? entry = AccessOf(share, caller) is not null
                ? WithOwnershipAt(DescribeShareDirectory(share.Name, container), container, container.Root)
                : DescribeDirectoryEntry(hiddenShareNames, hiddenShareNames.ResolvedRoot, share.Name, hiddenShareNames.ResolvedRoot);
            if (entry is not null)
            {
                entries.Add(entry);
            }
        }
    }

    // Null when the share's own directory is missing.
    private static ContentDirectoryEntry? DescribeShareDirectory(string name, ContentContainer container) =>
        container.FileSystem.GetEntryKind(container.Root) == ContentEntryKind.Directory
            ? new ContentDirectoryEntry(
                name,
                ContentEntryKind.Directory,
                null,
                container.FileSystem.GetLastWriteTimeUtc(container.Root).ToUniversalTime())
            : null;

    /// <summary>
    /// Writes an upload read from <paramref name="source"/> to the file at a mapped location,
    /// creating it or replacing what it held, within
    /// <see cref="ContentExposureOptions.MaxUploadBytes"/>.
    /// </summary>
    /// <remarks>
    /// <para>
    /// Nothing is written, and <see cref="ContentUploadResult.NotPermitted"/> returned, when
    /// <see cref="ContentExposureOptions.AllowUploads"/> is off, when the exposure options hide
    /// the location (a dot-file, or a path through a symbolic link that is not followed), when
    /// the request path ended in <c>/</c>, when the location is a directory, or when it is not directly inside an existing directory.
    /// </para>
    /// <para>
    /// The upload is written to a temporary dot-file beside the target, named
    /// <c>.surl-upload-</c> and a fresh GUID, and renamed over the target through
    /// <see cref="IContentFileSystem.MoveFileReplacing(string, string)"/> only once all of it
    /// is written. Bytes are counted as they are read. Each read asks for no more than one byte
    /// past the limit, so reading stops at most one byte past it: the upload is then
    /// <see cref="ContentUploadResult.TooLarge"/>, and the temporary file is deleted through the
    /// seam. An upload of exactly the limit is written. A write or rename that throws,
    /// cancellation included, deletes the temporary file too before the exception goes on.
    /// Either way a file the upload would replace is kept, byte for byte, until the upload is
    /// written.
    /// </para>
    /// <para>
    /// A read-only file (<see cref="IsReadOnlyFile(ContentPathMapping)"/>) is
    /// <see cref="ContentUploadResult.NotPermitted"/> before a temporary file is created, a byte
    /// read or the fault plan asked; one made read-only while the bytes arrived is too, the
    /// temporary file deleted. So is an <see cref="UnauthorizedAccessException"/> the file system
    /// throws while the temporary file is created, given the target's bytes or renamed over the
    /// target; one <paramref name="source"/> throws goes on (ADR-0198 decision 2).
    /// </para>
    /// </remarks>
    /// <param name="mapping">A mapping this content store returned with
    /// <see cref="ContentPathMapping.IsMapped"/> set.</param>
    /// <param name="source">The upload's bytes, read to its end.</param>
    /// <param name="cancellationToken">Checked before the temporary file is created and before
    /// every read; cancellation throws <see cref="OperationCanceledException"/>.</param>
    /// <returns>Whether the upload was written, not permitted, or too large.</returns>
    /// <exception cref="ArgumentException"><paramref name="mapping"/> is a refusal.</exception>
    public Task<ContentUploadResult> WriteUploadAsync(ContentPathMapping mapping, Stream source, CancellationToken cancellationToken) =>
        UploadAsync(mapping, source, appending: false, cancellationToken);

    /// <summary>
    /// Appends an upload read from <paramref name="source"/> to the file at a mapped location,
    /// creating it when nothing is there, within <see cref="ContentExposureOptions.MaxUploadBytes"/>
    /// counted over the existing length and the appended bytes together.
    /// </summary>
    /// <remarks>
    /// <para>
    /// Every rule of <see cref="WriteUploadAsync(ContentPathMapping, Stream, CancellationToken)"/>
    /// applies: the same locations are <see cref="ContentUploadResult.NotPermitted"/>, and the
    /// result is written to a temporary dot-file beside the target and renamed over it only once
    /// all of it is written. The temporary file is first given a copy of the existing file's
    /// bytes, then the upload's.
    /// </para>
    /// <para>
    /// When the existing length and the bytes read pass the limit (ADR-0006 section 5), the
    /// append is <see cref="ContentUploadResult.TooLarge"/>: the temporary file is deleted and
    /// the existing file is kept, byte for byte. An existing file already past the limit makes
    /// every append too large, without a byte of the upload read.
    /// </para>
    /// </remarks>
    /// <param name="mapping">A mapping this content store returned with
    /// <see cref="ContentPathMapping.IsMapped"/> set.</param>
    /// <param name="source">The appended bytes, read to its end.</param>
    /// <param name="cancellationToken">Checked before the temporary file is created and before
    /// every read; cancellation throws <see cref="OperationCanceledException"/>.</param>
    /// <returns>Whether the append was written, not permitted, or too large.</returns>
    /// <exception cref="ArgumentException"><paramref name="mapping"/> is a refusal.</exception>
    public Task<ContentUploadResult> AppendUploadAsync(ContentPathMapping mapping, Stream source, CancellationToken cancellationToken) =>
        UploadAsync(mapping, source, appending: true, cancellationToken);

    /// <summary>
    /// Opens a random-access upload to the file at a mapped location: a
    /// <see cref="ContentUploadSession"/> written and read at any offset, resized, and committed
    /// over the target or discarded (ADR-0054 decision 14 item 4).
    /// </summary>
    /// <remarks>
    /// <para>
    /// The answer, first match wins: <see cref="ContentUploadOpeningResult.NotPermitted"/> when
    /// <see cref="ContentExposureOptions.AllowUploads"/> is off;
    /// <see cref="ContentUploadOpeningResult.IsADirectory"/> for a visible directory, the served
    /// root included; <see cref="ContentUploadOpeningResult.NoSuchDirectory"/> when the location
    /// is not directly inside an existing directory;
    /// <see cref="ContentUploadOpeningResult.NotPermitted"/> when it is hidden, under
    /// <c>/.surl</c>, or asked for with a trailing <c>/</c>;
    /// <see cref="ContentUploadOpeningResult.Exists"/> for a file when the opening refuses one;
    /// <see cref="ContentUploadOpeningResult.NotPermitted"/> for a read-only file
    /// (<see cref="IsReadOnlyFile(ContentPathMapping)"/>);
    /// <see cref="ContentUploadOpeningResult.Absent"/> for nothing when the opening does not
    /// create a missing file; otherwise <see cref="ContentUploadOpeningResult.Opened"/>.
    /// <see cref="ContentUploadOpeningResult.NotPermitted"/> also answers an
    /// <see cref="UnauthorizedAccessException"/> the file system throws while the temporary file
    /// is created or given the target's bytes (ADR-0198 decision 2).
    /// </para>
    /// <para>
    /// An opened upload lives in a temporary dot-file beside the target, holding a copy of the
    /// target's bytes when the opening starts from them and a file is there, else nothing. The
    /// target is untouched until the session commits. A copy that throws, cancellation included,
    /// deletes the temporary file before the exception goes on.
    /// </para>
    /// </remarks>
    /// <param name="mapping">A mapping this content store returned with
    /// <see cref="ContentPathMapping.IsMapped"/> set.</param>
    /// <param name="opening">What the upload starts from, and what it does about a file that is
    /// there or missing.</param>
    /// <param name="cancellationToken">Checked before anything is looked at and while the
    /// target's bytes are copied; cancellation throws
    /// <see cref="OperationCanceledException"/>.</param>
    /// <returns>The result and, when opened, the session, which the caller disposes.</returns>
    /// <exception cref="ArgumentException"><paramref name="mapping"/> is a refusal.</exception>
    /// <exception cref="ArgumentNullException"><paramref name="opening"/> is null.</exception>
    public async Task<ContentUploadOpeningOutcome> OpenUploadAsync(ContentPathMapping mapping, ContentUploadOpening opening, CancellationToken cancellationToken)
    {
        string location = RequireLocation(mapping);
        ArgumentNullException.ThrowIfNull(opening);
        cancellationToken.ThrowIfCancellationRequested();
        CreateHiddenShareNamesFolderBeforeAWriteOfAName(mapping);
        IContentFileSystem fileSystem = FileSystemOf(mapping);
        ContentEntryKind kind = mapping.IsAnsweredAsAbsent ? ContentEntryKind.None : fileSystem.GetEntryKind(location);
        ContentUploadOpeningResult result = UploadOpeningResult(mapping, location, kind, opening);
        if (result != ContentUploadOpeningResult.Opened)
        {
            return new ContentUploadOpeningOutcome(result, null);
        }

        bool copiesTheTarget = opening.StartsFromExistingBytes && kind == ContentEntryKind.File;
        ContentUploadSession? session = await StartUploadSessionAsync(mapping, location, copiesTheTarget, cancellationToken);
        return new ContentUploadOpeningOutcome(session is null ? ContentUploadOpeningResult.NotPermitted : result, session);
    }

    /// <summary>
    /// Deletes the file at a mapped location.
    /// </summary>
    /// <remarks>
    /// <see cref="ContentChangeResult.NotPermitted"/> when
    /// <see cref="ContentExposureOptions.AllowUploads"/> is off; otherwise
    /// <see cref="ContentChangeResult.Absent"/> for a location that is hidden, holds a directory
    /// or nothing, or is asked for with a trailing <c>/</c>. A symbolic link that is followed is
    /// resolved, so its final target is deleted. A read-only file is kept, and
    /// <see cref="ContentChangeResult.NotPermitted"/> (ADR-0198 decision 2).
    /// </remarks>
    /// <param name="mapping">A mapping this content store returned with
    /// <see cref="ContentPathMapping.IsMapped"/> set.</param>
    /// <returns><see cref="ContentChangeResult.Done"/>, <see cref="ContentChangeResult.Absent"/>
    /// or <see cref="ContentChangeResult.NotPermitted"/>.</returns>
    /// <exception cref="ArgumentException"><paramref name="mapping"/> is a refusal.</exception>
    public ContentChangeResult DeleteFile(ContentPathMapping mapping)
    {
        string location = RequireLocation(mapping);
        return mapping.PeerLink is { } link ? RemoveLink(link) : DeleteReachedFile(mapping, location);
    }

    /// <summary>
    /// Deletes the file a write through <paramref name="mapping"/> reaches: <see cref="DeleteFile"/>,
    /// except that behind a peer-made link the target is deleted and the link stays (ADR-0242
    /// decision 8). For a server taking back what it has just written, such as an object whose
    /// metadata was refused.
    /// </summary>
    /// <param name="mapping">A mapping this content store returned with
    /// <see cref="ContentPathMapping.IsMapped"/> set.</param>
    /// <returns>As <see cref="DeleteFile"/>.</returns>
    /// <exception cref="ArgumentException"><paramref name="mapping"/> is a refusal.</exception>
    public ContentChangeResult DeleteFileAfterLinks(ContentPathMapping mapping) =>
        DeleteReachedFile(mapping, RequireLocation(mapping));

    private ContentChangeResult DeleteReachedFile(ContentPathMapping mapping, string location)
    {
        if (!PermitsWrites(mapping))
        {
            return ContentChangeResult.NotPermitted;
        }

        if (CurrentEntryKind(mapping, location) != ContentEntryKind.File)
        {
            return ContentChangeResult.Absent;
        }

        if (FileSystemOf(mapping).IsReadOnlyFile(location))
        {
            return ContentChangeResult.NotPermitted;
        }

        DateTimeOffset? folderTime = HiddenFolderTimeBeforeAChangeAt(mapping, location);
        FileSystemOf(mapping).DeleteFile(location);
        ForgetOwners(OwnerKeyAt(mapping, location));
        hiddenFolderWatch.TouchRootIfChangedFrom(folderTime);
        eventsAndFaults.PublishChange(StoreChange.Deleted, PublishedNameOf(mapping, location), null, exchangeId: mapping.Caller!.ExchangeId);
        return ContentChangeResult.Done;
    }

    /// <summary>
    /// Renames the file or directory at one mapped location to another, replacing a file there.
    /// </summary>
    /// <remarks>
    /// <para>
    /// <see cref="ContentChangeResult.NotPermitted"/> when
    /// <see cref="ContentExposureOptions.AllowUploads"/> is off. Otherwise, in this order:
    /// <see cref="ContentChangeResult.Absent"/> when the source is hidden or holds nothing (or a
    /// file asked for with a trailing <c>/</c>); <see cref="ContentChangeResult.NotPermitted"/>
    /// when the source or the destination is the served root, the destination is hidden or
    /// under <c>/.surl</c>, a file's destination ends in <c>/</c>, or a directory's destination
    /// is inside it;
    /// <see cref="ContentChangeResult.Done"/>, changing nothing, when both name one location;
    /// <see cref="ContentChangeResult.NoSuchDirectory"/> when the destination is not directly
    /// inside an existing directory; and <see cref="ContentChangeResult.Exists"/> when a
    /// directory is at the destination, or a file is and the source is a directory.
    /// A read-only file at the destination is not replaced:
    /// <see cref="ContentChangeResult.NotPermitted"/>. A read-only source is renamed, and stays
    /// read-only (ADR-0198 decision 2).
    /// </para>
    /// <para>
    /// A file is renamed through <see cref="IContentFileSystem.MoveFileReplacing(string, string)"/>
    /// and a directory, with everything inside it, through
    /// <see cref="IContentFileSystem.MoveDirectory(string, string)"/>. Symbolic links that are
    /// followed are resolved, so the source's final target is what moves.
    /// </para>
    /// </remarks>
    /// <param name="source">The mapping of the entry to rename.</param>
    /// <param name="destination">The mapping of its new name.</param>
    /// <returns>What became of the rename.</returns>
    /// <exception cref="ArgumentException"><paramref name="source"/> or
    /// <paramref name="destination"/> is a refusal.</exception>
    public ContentChangeResult RenameEntry(ContentPathMapping source, ContentPathMapping destination) =>
        Rename(source, destination, replacingAFile: true);

    /// <summary>
    /// Renames the file or directory at one mapped location to another where nothing is.
    /// </summary>
    /// <remarks>
    /// <para>
    /// <see cref="RenameEntry(ContentPathMapping, ContentPathMapping)"/>'s rules, except that any
    /// entry at the destination answers <see cref="ContentChangeResult.Exists"/>: a file there is
    /// never replaced, and a source renamed onto itself is in its own way (ADR-0054 decision 14).
    /// </para>
    /// <para>
    /// A file is renamed through
    /// <see cref="IContentFileSystem.MoveFileWithoutReplacing(string, string)"/>, so a file that
    /// appears at the destination after the check is still not replaced, and a directory
    /// through <see cref="IContentFileSystem.MoveDirectory(string, string)"/>.
    /// </para>
    /// </remarks>
    /// <param name="source">The mapping of the entry to rename.</param>
    /// <param name="destination">The mapping of its new name.</param>
    /// <returns>What became of the rename.</returns>
    /// <exception cref="ArgumentException"><paramref name="source"/> or
    /// <paramref name="destination"/> is a refusal.</exception>
    public ContentChangeResult RenameEntryWithoutReplacing(ContentPathMapping source, ContentPathMapping destination) =>
        Rename(source, destination, replacingAFile: false);

    /// <summary>
    /// Sets when the file or directory at a mapped location was last written.
    /// </summary>
    /// <remarks>
    /// <see cref="ContentChangeResult.NotPermitted"/> when
    /// <see cref="ContentExposureOptions.AllowUploads"/> is off;
    /// <see cref="ContentChangeResult.Absent"/> when the location holds nothing, is hidden, or
    /// is a file asked for with a trailing <c>/</c>. A symbolic link that is followed is
    /// resolved, so its final target's time is set.
    /// </remarks>
    /// <param name="mapping">A mapping this content store returned with
    /// <see cref="ContentPathMapping.IsMapped"/> set.</param>
    /// <param name="lastWriteTime">The last write time to set.</param>
    /// <returns><see cref="ContentChangeResult.Done"/>, <see cref="ContentChangeResult.Absent"/>
    /// or <see cref="ContentChangeResult.NotPermitted"/>.</returns>
    /// <exception cref="ArgumentException"><paramref name="mapping"/> is a refusal.</exception>
    public ContentChangeResult SetLastWriteTime(ContentPathMapping mapping, DateTimeOffset lastWriteTime)
    {
        string location = RequireLocation(mapping);
        if (!PermitsWrites(mapping))
        {
            return ContentChangeResult.NotPermitted;
        }

        if (CurrentEntryKind(mapping, location) == ContentEntryKind.None)
        {
            return ContentChangeResult.Absent;
        }

        FileSystemOf(mapping).SetLastWriteTimeUtc(location, lastWriteTime.ToUniversalTime());
        return ContentChangeResult.Done;
    }

    /// <summary>
    /// Marks the file at a mapped location read-only for a peer that asked for it (an SFTP
    /// <c>chmod</c> that takes the owner's write bit away, BL-2363). A peer can only ever add the
    /// mark: lifting it stays the test's (<see cref="SetFileReadOnlyForTheTest(string, bool)"/>).
    /// </summary>
    /// <remarks>
    /// <see cref="ContentChangeResult.NotPermitted"/> when
    /// <see cref="ContentExposureOptions.AllowUploads"/> is off, the location is hidden or the
    /// share is read-only; <see cref="ContentChangeResult.Absent"/> when no file is there.
    /// A file already read-only is left as it is and publishes nothing; otherwise one
    /// <see cref="StoreChange.MadeReadOnly"/> change is published.
    /// </remarks>
    /// <param name="mapping">A mapping this content store returned with
    /// <see cref="ContentPathMapping.IsMapped"/> set.</param>
    /// <returns><see cref="ContentChangeResult.Done"/>, <see cref="ContentChangeResult.Absent"/>
    /// or <see cref="ContentChangeResult.NotPermitted"/>.</returns>
    /// <exception cref="ArgumentException"><paramref name="mapping"/> is a refusal.</exception>
    public ContentChangeResult MarkFileReadOnly(ContentPathMapping mapping)
    {
        string location = RequireLocation(mapping);
        if (!PermitsWrites(mapping))
        {
            return ContentChangeResult.NotPermitted;
        }

        if (CurrentEntryKind(mapping, location) != ContentEntryKind.File)
        {
            return ContentChangeResult.Absent;
        }

        if (!FileSystemOf(mapping).IsReadOnlyFile(location))
        {
            FileSystemOf(mapping).SetFileReadOnly(location, true);
            eventsAndFaults.PublishChange(StoreChange.MadeReadOnly, PublishedNameOf(mapping, location), null, exchangeId: mapping.Caller!.ExchangeId);
        }

        return ContentChangeResult.Done;
    }

    /// <summary>
    /// Creates a directory at a mapped location, directly inside an existing directory.
    /// </summary>
    /// <remarks>
    /// <see cref="ContentChangeResult.NotPermitted"/> when
    /// <see cref="ContentExposureOptions.AllowUploads"/> is off or the location is hidden or
    /// under <c>/.surl</c>; <see cref="ContentChangeResult.Exists"/> when a file or directory is
    /// already there; <see cref="ContentChangeResult.NoSuchDirectory"/> when the directory above
    /// it does not exist. A directory above is never created.
    /// </remarks>
    /// <param name="mapping">A mapping this content store returned with
    /// <see cref="ContentPathMapping.IsMapped"/> set.</param>
    /// <returns>What became of the creation.</returns>
    /// <exception cref="ArgumentException"><paramref name="mapping"/> is a refusal.</exception>
    public ContentChangeResult CreateDirectory(ContentPathMapping mapping)
    {
        string location = RequireLocation(mapping);
        if (mapping.PeerLink is { } link)
        {
            return PermitsWrites(link) ? ContentChangeResult.Exists : ContentChangeResult.NotPermitted;
        }

        if (!PermitsWrites(mapping) || mapping.IsAnsweredAsAbsent)
        {
            return ContentChangeResult.NotPermitted;
        }

        CreateHiddenShareNamesFolderBeforeAWriteOfAName(mapping);
        IContentFileSystem fileSystem = FileSystemOf(mapping);
        if (fileSystem.GetEntryKind(location) != ContentEntryKind.None)
        {
            return ContentChangeResult.Exists;
        }

        if (!IsDirectlyInsideADirectory(fileSystem, location))
        {
            return ContentChangeResult.NoSuchDirectory;
        }

        DateTimeOffset? folderTime = HiddenFolderTimeBeforeAChangeAt(mapping, location);
        fileSystem.CreateDirectory(location);
        hiddenFolderWatch.TouchRootIfChangedFrom(folderTime);
        eventsAndFaults.PublishChange(StoreChange.Created, PublishedNameOf(mapping, location), null, exchangeId: mapping.Caller!.ExchangeId);
        return ContentChangeResult.Done;
    }

    /// <summary>
    /// Removes the empty directory at a mapped location.
    /// </summary>
    /// <remarks>
    /// <see cref="ContentChangeResult.NotPermitted"/> when
    /// <see cref="ContentExposureOptions.AllowUploads"/> is off or the location is the served
    /// root; <see cref="ContentChangeResult.Absent"/> when it is hidden or holds a file or
    /// nothing; <see cref="ContentChangeResult.NotEmpty"/> when any entry is inside it, one the
    /// exposure options hide included, so nothing hidden is ever removed with it.
    /// </remarks>
    /// <param name="mapping">A mapping this content store returned with
    /// <see cref="ContentPathMapping.IsMapped"/> set.</param>
    /// <returns>What became of the removal.</returns>
    /// <exception cref="ArgumentException"><paramref name="mapping"/> is a refusal.</exception>
    public ContentChangeResult RemoveEmptyDirectory(ContentPathMapping mapping)
    {
        string location = RequireLocation(mapping);
        if (mapping.PeerLink is { } link)
        {
            return PermitsWrites(link) ? ContentChangeResult.Absent : ContentChangeResult.NotPermitted;
        }

        if (!PermitsWrites(mapping) || IsContainerRoot(mapping, location))
        {
            return ContentChangeResult.NotPermitted;
        }

        if (CurrentEntryKind(mapping, location) != ContentEntryKind.Directory)
        {
            return ContentChangeResult.Absent;
        }

        IContentFileSystem fileSystem = FileSystemOf(mapping);
        if (fileSystem.EnumerateDirectoryEntryNames(location).Any() || HasLinksBelow(OwnerKeyAt(mapping, location)))
        {
            return ContentChangeResult.NotEmpty;
        }

        DateTimeOffset? folderTime = HiddenFolderTimeBeforeAChangeAt(mapping, location);
        fileSystem.RemoveEmptyDirectory(location);
        ForgetOwners(OwnerKeyAt(mapping, location));
        hiddenFolderWatch.TouchRootIfChangedFrom(folderTime);
        eventsAndFaults.PublishChange(StoreChange.Deleted, PublishedNameOf(mapping, location), null, exchangeId: mapping.Caller!.ExchangeId);
        return ContentChangeResult.Done;
    }

    private ContentChangeResult Rename(ContentPathMapping source, ContentPathMapping destination, bool replacingAFile)
    {
        string from = RequireLocation(source);
        string to = RequireLocation(destination);
        if (source.PeerLink is { } sourceLink)
        {
            return RenameLink(sourceLink, destination, replacingAFile);
        }

        if (destination.PeerLink is { } destinationLink)
        {
            return RenameOntoALink(source, destinationLink);
        }

        if (!PermitsWrites(source) || !PermitsWrites(destination))
        {
            return ContentChangeResult.NotPermitted;
        }

        ContentEntryKind sourceKind = CurrentEntryKind(source, from);
        if (sourceKind == ContentEntryKind.None)
        {
            return ContentChangeResult.Absent;
        }

        CreateHiddenShareNamesFolderBeforeAWriteOfAName(destination);
        ContentChangeResult refusal = RenameRefusal(sourceKind, source, from, destination, to, replacingAFile);
        if (refusal != ContentChangeResult.Done || IsSamePath(from, to))
        {
            return refusal;
        }

        DateTimeOffset? folderTime = HiddenFolderTimeBeforeAChangeAt(destination, to);
        MoveEntry(FileSystemOf(source), sourceKind, from, to, replacingAFile);
        MoveOwners(OwnerKeyAt(source, from), OwnerKeyAt(destination, to));
        MoveLinks(OwnerKeyAt(source, from), OwnerKeyAt(destination, to));
        hiddenFolderWatch.TouchRootIfChangedFrom(folderTime);
        eventsAndFaults.PublishChange(StoreChange.Renamed, PublishedNameOf(destination, to), null, PublishedNameOf(source, from), source.Caller!.ExchangeId);
        return ContentChangeResult.Done;
    }

    // Done means nothing refuses the rename.
    // A rename never crosses from one share, or the root, into another: each may sit on its own
    // file system, and each is governed by its own rules (ADR-0102 decision 2.1).
    private static ContentChangeResult RenameRefusal(ContentEntryKind sourceKind, ContentPathMapping source, string from, ContentPathMapping destination, string to, bool replacingAFile)
    {
        bool isForbidden = source.Container!.RenameBoundary != destination.Container!.RenameBoundary
            || IsContainerRoot(source, from)
            || IsContainerRoot(destination, to)
            || destination.IsAnsweredAsAbsent
            || IsForbiddenDestinationFor(sourceKind, from, destination, to);
        return isForbidden ? ContentChangeResult.NotPermitted : RenameDestinationRefusal(FileSystemOf(source), sourceKind, from, to, replacingAFile);
    }

    // A file cannot take a name that ends in '/', and a directory cannot move inside itself.
    private static bool IsForbiddenDestinationFor(ContentEntryKind sourceKind, string from, ContentPathMapping destination, string to) =>
        sourceKind == ContentEntryKind.File
            ? destination.NamesADirectory
            : !IsSamePath(from, to) && IsInsideOrAt(to, from);

    // Only a rename that replaces a file lets a file stand at the destination, itself included.
    private static ContentChangeResult RenameDestinationRefusal(IContentFileSystem fileSystem, ContentEntryKind sourceKind, string from, string to, bool replacingAFile)
    {
        if (IsSamePath(from, to))
        {
            return replacingAFile ? ContentChangeResult.Done : ContentChangeResult.Exists;
        }

        if (!IsDirectlyInsideADirectory(fileSystem, to))
        {
            return ContentChangeResult.NoSuchDirectory;
        }

        bool isInTheWay = IsInTheWayOfARename(fileSystem.GetEntryKind(to), sourceKind == ContentEntryKind.File && replacingAFile);
        return isInTheWay || IsReadOnlyAndNotTheSource(fileSystem, from, to) ? RefusalOfTheDestination(isInTheWay) : ContentChangeResult.Done;
    }

    private static ContentChangeResult RefusalOfTheDestination(bool isInTheWay) =>
        isInTheWay ? ContentChangeResult.Exists : ContentChangeResult.NotPermitted;

    // A read-only file at the destination refuses the rename, unless it is the source itself: a
    // case-only rename on a disk that ignores case (ADR-0198 decision 2). The disk ignores case
    // when its listing of the folder holds no entry spelled as the destination is.
    private static bool IsReadOnlyAndNotTheSource(IContentFileSystem fileSystem, string from, string to) =>
        fileSystem.IsReadOnlyFile(to)
        && !(string.Equals(from, to, StringComparison.OrdinalIgnoreCase)
            && !fileSystem.EnumerateDirectoryEntryNames(ParentDirectoryOf(to)).Contains(Path.GetFileName(to), StringComparer.Ordinal));

    private static bool IsInTheWayOfARename(ContentEntryKind destinationKind, bool replacingAFile) =>
        destinationKind == ContentEntryKind.Directory
        || (destinationKind == ContentEntryKind.File && !replacingAFile);

    private static void MoveEntry(IContentFileSystem fileSystem, ContentEntryKind sourceKind, string from, string to, bool replacingAFile)
    {
        if (sourceKind == ContentEntryKind.Directory)
        {
            fileSystem.MoveDirectory(from, to);
        }
        else if (replacingAFile)
        {
            fileSystem.MoveFileReplacing(from, to);
        }
        else
        {
            fileSystem.MoveFileWithoutReplacing(from, to);
        }
    }

    private static bool IsContainerRoot(ContentPathMapping mapping, string location) =>
        IsSamePath(location, mapping.Container!.ResolvedRoot);

    /// <summary>
    /// Whether the configuration lets the mapping's caller write at its location:
    /// <see cref="ContentExposureOptions.AllowUploads"/> is on, the share is not read-only and the
    /// caller's share access grants writing. A file's read-only mark does not change the answer.
    /// </summary>
    /// <param name="mapping">A mapping this content store returned with
    /// <see cref="ContentPathMapping.IsMapped"/> set.</param>
    /// <returns>Whether writes are permitted there.</returns>
    /// <exception cref="ArgumentException"><paramref name="mapping"/> is a refusal.</exception>
    public bool PermitsWrites(ContentPathMapping mapping)
    {
        RequireLocation(mapping);
        return ExposureOptions.AllowUploads && !mapping.Container!.IsReadOnly && !mapping.DeniesWrites;
    }

    // The names of hidden shares lie in a folder made only when a permitted write is about to be
    // judged at one of them, so a store no such caller writes to never gains it (ADR-0194). A path
    // below a name needs that name's folder to be there already. Creating a folder that is already
    // there does nothing.
    private void CreateHiddenShareNamesFolderBeforeAWriteOfAName(ContentPathMapping mapping)
    {
        if (mapping.Container == hiddenShareNames
            && PermitsWrites(mapping)
            && IsSamePath(ParentDirectoryOf(mapping.Location!), hiddenShareNames.ResolvedRoot))
        {
            hiddenShareNames.FileSystem.CreateDirectory(hiddenShareNames.Root);
        }
    }

    private bool IsDirectEntryOfHiddenShareNames(ContentPathMapping mapping, string location) =>
        mapping.Container == hiddenShareNames
        && IsSamePath(ParentDirectoryOf(location), hiddenShareNames.ResolvedRoot);

    // The folder's last write time before a change at one of its names, else null: only such a
    // change moves it, and the root takes the same time after (ADR-0194 Amendment 2).
    private DateTimeOffset? HiddenFolderTimeBeforeAChangeAt(ContentPathMapping mapping, string location) =>
        IsDirectEntryOfHiddenShareNames(mapping, location) ? hiddenFolderWatch.ReadFolderTime() : null;

    private static IContentFileSystem FileSystemOf(ContentPathMapping mapping) => mapping.Container!.FileSystem;

    private static bool IsDirectlyInsideADirectory(IContentFileSystem fileSystem, string location) =>
        !IsSamePath(ParentDirectoryOf(location), location)
        && fileSystem.GetEntryKind(ParentDirectoryOf(location)) == ContentEntryKind.Directory;

    // An out-of-space fault answers as a full store does: TooLarge, before a byte is read.
    private async Task<ContentUploadResult> UploadAsync(ContentPathMapping mapping, Stream source, bool appending, CancellationToken cancellationToken)
    {
        string location = RequireLocation(mapping);
        ArgumentNullException.ThrowIfNull(source);
        cancellationToken.ThrowIfCancellationRequested();
        CreateHiddenShareNamesFolderBeforeAWriteOfAName(mapping);
        if (!IsUploadPermitted(mapping, location))
        {
            return ContentUploadResult.NotPermitted;
        }

        string name = PublishedNameOf(mapping, location);
        if (await eventsAndFaults.RunsOutOfSpaceAsync(name, mapping.Caller!, cancellationToken))
        {
            return ContentUploadResult.TooLarge;
        }

        DateTimeOffset? folderTime = HiddenFolderTimeBeforeAChangeAt(mapping, location);
        (ContentUploadResult result, long writtenLength) = await WriteThroughTemporaryFileAsync(FileSystemOf(mapping), location, source, appending, RenameOverWritableTarget, cancellationToken);
        if (result != ContentUploadResult.Written)
        {
            return result;
        }

        hiddenFolderWatch.TouchRootIfChangedFrom(folderTime);

        eventsAndFaults.PublishChange(StoreChange.Written, name, writtenLength, exchangeId: mapping.Caller!.ExchangeId);
        return ContentUploadResult.Written;
    }

    // The name a change is published under: the request path that reaches the location, '/'
    // separated, a share's name first (ADR-0129). Never a full path on the host.
    private static string PublishedNameOf(ContentPathMapping mapping, string location) =>
        PublishedNameOf(mapping.Container!, location);

    private static string PublishedNameOf(ContentContainer container, string location)
    {
        string relative = Path.GetRelativePath(container.ResolvedRoot, location)
            .Replace(Path.DirectorySeparatorChar, '/')
            .Replace(Path.AltDirectorySeparatorChar, '/');
        return container.PublishedPrefix + "/" + relative;
    }

    private ContentUploadOpeningResult UploadOpeningResult(ContentPathMapping mapping, string location, ContentEntryKind kind, ContentUploadOpening opening)
    {
        // A reserved or hidden path is refused before its folder is looked for (ADR-0031 decision 5).
        if (!PermitsWrites(mapping) || mapping.IsAnsweredAsAbsent)
        {
            return ContentUploadOpeningResult.NotPermitted;
        }

        if (opening.RefusesExistingFile && mapping.PeerLink is not null)
        {
            return ContentUploadOpeningResult.Exists;
        }

        if (kind == ContentEntryKind.Directory)
        {
            return ContentUploadOpeningResult.IsADirectory;
        }

        if (!IsDirectlyInsideADirectory(FileSystemOf(mapping), location))
        {
            return ContentUploadOpeningResult.NoSuchDirectory;
        }

        return mapping.NamesADirectory
            ? ContentUploadOpeningResult.NotPermitted
            : WritableUploadOpeningResult(FileSystemOf(mapping), location, UploadOpeningResultFor(kind == ContentEntryKind.File, opening));
    }

    // An opening that would otherwise be opened is refused for a read-only file; one that
    // refuses any existing file has already answered Exists.
    private static ContentUploadOpeningResult WritableUploadOpeningResult(IContentFileSystem fileSystem, string location, ContentUploadOpeningResult result) =>
        result == ContentUploadOpeningResult.Opened && fileSystem.IsReadOnlyFile(location)
            ? ContentUploadOpeningResult.NotPermitted
            : result;

    private static ContentUploadOpeningResult UploadOpeningResultFor(bool fileIsThere, ContentUploadOpening opening) =>
        fileIsThere
            ? (opening.RefusesExistingFile ? ContentUploadOpeningResult.Exists : ContentUploadOpeningResult.Opened)
            : (opening.CreatesMissingFile ? ContentUploadOpeningResult.Opened : ContentUploadOpeningResult.Absent);

    // Null when the file system refused to stage the upload.
    private async Task<ContentUploadSession?> StartUploadSessionAsync(ContentPathMapping mapping, string location, bool copiesTheTarget, CancellationToken cancellationToken)
    {
        IContentFileSystem fileSystem = FileSystemOf(mapping);
        string temporaryLocation = TemporaryUploadLocationBeside(location);
        StagedUpload? staged = await StageUploadAsync(fileSystem, temporaryLocation, fileSystem.OpenFileForAsyncReadWrite, copiesTheTarget ? location : null, cancellationToken);
        if (staged is null)
        {
            return null;
        }

        var target = new ContentUploadTarget(location, PublishedNameOf(mapping, location), mapping.Caller!);
        HiddenShareNamesFolderWatch? watch = IsDirectEntryOfHiddenShareNames(mapping, location) ? hiddenFolderWatch : null;
        return new ContentUploadSession(fileSystem, temporaryLocation, target, staged.Value.TemporaryFile, ExposureOptions.MaxUploadBytes, eventsAndFaults, watch);
    }

    private static async Task<long> CopyExistingFileAsync(IContentFileSystem fileSystem, string location, Stream destination, CancellationToken cancellationToken)
    {
        await using Stream existing = fileSystem.OpenFileForAsyncRead(location);
        return await CopyAtMostAsync(existing, destination, long.MaxValue, cancellationToken);
    }

    // A dot-file beside the target, so the store neither serves nor lists it by default, and the
    // rename stays inside one directory. The name leaves out the target's own, so it is never
    // longer than a file name may be, and a fresh GUID keeps two uploads to one file apart.
    private static string TemporaryUploadLocationBeside(string location) =>
        Path.Join(ParentDirectoryOf(location), $".surl-upload-{Guid.NewGuid():N}");

    private bool IsUploadPermitted(ContentPathMapping mapping, string location) =>
        PermitsWrites(mapping)
        && !mapping.IsAnsweredAsAbsent
        && !mapping.NamesADirectory
        && FileSystemOf(mapping).GetEntryKind(location) != ContentEntryKind.Directory
        && FileSystemOf(mapping).GetEntryKind(ParentDirectoryOf(location)) == ContentEntryKind.Directory
        && !FileSystemOf(mapping).IsReadOnlyFile(location);

    // The span overload of GetDirectoryName keeps the path spelled as the seam spelled it; the
    // string overload rewrites every separator on Windows, and the seam compares ordinally.
    private static string ParentDirectoryOf(string location)
    {
        ReadOnlySpan<char> parent = Path.GetDirectoryName(location.AsSpan());
        return parent.IsEmpty ? location : parent.ToString();
    }

    // Counts from alreadyWritten, the bytes an append copied from the existing file, so the limit
    // covers the whole file; a count already past it reads nothing. Returns the whole length
    // written, or null when it passed the limit.
    private async Task<long?> CopyWithinUploadLimitAsync(Stream source, Stream destination, long alreadyWritten, CancellationToken cancellationToken)
    {
        long limit = ExposureOptions.MaxUploadBytes;
        byte[] buffer = new byte[CopyBufferSize];
        long received = alreadyWritten;
        while (IsWithinUploadLimit(received))
        {
            cancellationToken.ThrowIfCancellationRequested();
            int wanted = limit == 0 ? buffer.Length : (int)Math.Min(buffer.Length, limit - received + 1);
            int read = await source.ReadAsync(buffer.AsMemory(0, wanted), cancellationToken);
            if (read == 0)
            {
                return received;
            }

            received += read;
            if (IsWithinUploadLimit(received))
            {
                await destination.WriteAsync(buffer.AsMemory(0, read), cancellationToken);
            }
        }

        return null;
    }

    private bool IsWithinUploadLimit(long byteCount) =>
        ExposureOptions.MaxUploadBytes == 0 || byteCount <= ExposureOptions.MaxUploadBytes;

    private ContentEntryKind CurrentEntryKind(ContentPathMapping mapping, string location) =>
        mapping.IsAnsweredAsAbsent
            ? ContentEntryKind.None
            : EntryKindAnswering(mapping.NamesADirectory, FileSystemOf(mapping).GetEntryKind(location));

    // A request path that ends in '/' names a directory, so a file there answers it as nothing,
    // as a POSIX file system answers "file.txt/" with ENOTDIR (ADR-0018).
    private static ContentEntryKind EntryKindAnswering(bool namesADirectory, ContentEntryKind kind) =>
        namesADirectory && kind == ContentEntryKind.File ? ContentEntryKind.None : kind;

    private bool IsHiddenByExposureOptions(string[] segments, string resolved, string unresolved) =>
        (!ExposureOptions.ServeDotFiles && Array.Exists(segments, IsDotFileName))
        || (!ExposureOptions.FollowSymbolicLinks && !IsSamePath(resolved, unresolved));

    private bool IsEntryHiddenByExposureOptions(string name, string resolved, string unresolved) =>
        (!ExposureOptions.ServeDotFiles && IsDotFileName(name))
        || (!ExposureOptions.FollowSymbolicLinks && !IsSamePath(resolved, unresolved));

    private static bool IsDotFileName(string name) => name.StartsWith('.');

    // ADR-0031 decision 5: the path as asked for and the path its links resolve to are both
    // checked, so neither a request for /.SURL/lock nor a link into <root>/.surl reaches it.
    private static bool IsInServiceStateFolder(string resolved, string unresolved, string resolvedRoot) =>
        HasServiceStateFolderAsFirstSegment(resolved, resolvedRoot)
        || HasServiceStateFolderAsFirstSegment(unresolved, resolvedRoot);

    // The path is inside or at the root, spelled from its start as the root is (IsInsideOrAt).
    private static bool HasServiceStateFolderAsFirstSegment(string path, string resolvedRoot)
    {
        string trimmedRoot = Path.TrimEndingDirectorySeparator(resolvedRoot);
        ReadOnlySpan<char> relative = path.AsSpan(trimmedRoot.Length)
            .TrimStart([Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar]);
        int separator = relative.IndexOfAny(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
        ReadOnlySpan<char> firstSegment = separator < 0 ? relative : relative[..separator];
        return firstSegment.Equals(ServiceStateFolderName, StringComparison.OrdinalIgnoreCase);
    }

    private static bool IsSamePath(string left, string right) =>
        string.Equals(Path.TrimEndingDirectorySeparator(left), Path.TrimEndingDirectorySeparator(right), StringComparison.Ordinal);

    private ContentDirectoryEntry? WithOwnershipAt(ContentDirectoryEntry? entry, ContentContainer container, string location)
    {
        if (entry is null)
        {
            return null;
        }

        Ownership ownership = OwnershipAt(container, location);
        return entry with { OwnerId = ownership.OwnerId, GroupId = ownership.GroupId };
    }

    private ContentDirectoryEntry? DescribeDirectoryEntry(ContentContainer container, string directory, string name, string resolvedRoot)
    {
        if (RequestPathSegments.CheckSegment(name) != ContentPathRefusal.None)
        {
            return null;
        }

        string unresolved = Path.Join(directory, name);
        string resolved = container.FileSystem.ResolveFinalPath(unresolved);
        return IsEntryListed(name, resolved, unresolved, resolvedRoot)
            ? WithOwnershipAt(DescribeListedEntry(container.FileSystem, name, resolved), container, resolved)
            : null;
    }

    private bool IsEntryListed(string name, string resolved, string unresolved, string resolvedRoot) =>
        IsInsideOrAt(resolved, resolvedRoot)
        && !IsInServiceStateFolder(resolved, unresolved, resolvedRoot)
        && !IsEntryHiddenByExposureOptions(name, resolved, unresolved);

    private static ContentDirectoryEntry? DescribeListedEntry(IContentFileSystem fileSystem, string name, string resolved)
    {
        return fileSystem.GetEntryKind(resolved) switch
        {
            ContentEntryKind.File => new ContentDirectoryEntry(
                name,
                ContentEntryKind.File,
                fileSystem.GetFileLength(resolved),
                fileSystem.GetLastWriteTimeUtc(resolved).ToUniversalTime())
            {
                IsReadOnly = fileSystem.IsReadOnlyFile(resolved),
            },
            ContentEntryKind.Directory => new ContentDirectoryEntry(
                name,
                ContentEntryKind.Directory,
                null,
                fileSystem.GetLastWriteTimeUtc(resolved).ToUniversalTime()),
            _ => null,
        };
    }

    private static async Task<long> CopyAtMostAsync(Stream source, Stream destination, long byteCount, CancellationToken cancellationToken)
    {
        byte[] buffer = new byte[(int)Math.Min(CopyBufferSize, Math.Max(byteCount, 1))];
        long copied = 0;
        while (copied < byteCount)
        {
            cancellationToken.ThrowIfCancellationRequested();
            int wanted = (int)Math.Min(buffer.Length, byteCount - copied);
            int read = await source.ReadAsync(buffer.AsMemory(0, wanted), cancellationToken);
            if (read == 0)
            {
                break;
            }

            await destination.WriteAsync(buffer.AsMemory(0, read), cancellationToken);
            copied += read;
        }

        return copied;
    }

    private static string RequireLocation(ContentPathMapping mapping)
    {
        ArgumentNullException.ThrowIfNull(mapping);
        return mapping.Location ?? throw new ArgumentException("The request path was refused, so it has no location.", nameof(mapping));
    }

    // ADR-0018: a full path, or one that starts with a directory separator; never one whose
    // meaning depends on the current directory.
    internal static void ThrowUnlessIndependentOfTheCurrentDirectory(string path, string parameterName)
    {
        ArgumentException.ThrowIfNullOrEmpty(path, parameterName);
        if (!(Path.IsPathFullyQualified(path)
            || path[0] == Path.DirectorySeparatorChar
            || path[0] == Path.AltDirectorySeparatorChar))
        {
            throw new ArgumentException("The path must be a full path, not one relative to the current directory.", parameterName);
        }
    }

    // ADR-0102 decision 2.1: a share or bucket name is one segment a request path may hold, and
    // never the service-state folder.
    internal static void ThrowUnlessTopLevelFolderName(string name, string parameterName)
    {
        ArgumentException.ThrowIfNullOrEmpty(name, parameterName);
        if (RequestPathSegments.CheckSegment(name) != ContentPathRefusal.None
            || string.Equals(name, ServiceStateFolderName, StringComparison.OrdinalIgnoreCase))
        {
            throw new ArgumentException($"{name} is not a valid folder name.", parameterName);
        }
    }

    private static bool IsInsideOrAt(string path, string root)
    {
        string trimmedRoot = Path.TrimEndingDirectorySeparator(root);
        if (string.Equals(Path.TrimEndingDirectorySeparator(path), trimmedRoot, StringComparison.Ordinal))
        {
            return true;
        }

        string prefix = Path.EndsInDirectorySeparator(trimmedRoot)
            ? trimmedRoot
            : trimmedRoot + Path.DirectorySeparatorChar;
        return path.StartsWith(prefix, StringComparison.Ordinal);
    }
}
