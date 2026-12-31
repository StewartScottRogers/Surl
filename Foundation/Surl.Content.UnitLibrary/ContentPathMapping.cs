namespace Surl.Content;

/// <summary>
/// The outcome of mapping a request path onto the served root: either a location inside the
/// root, or a refusal carrying its reason.
/// </summary>
/// <remarks>
/// A path the store's <see cref="ContentExposureOptions"/> hide - a dot-file, or a path through
/// a symbolic link that is not followed - is mapped with <see cref="EntryKind"/> set to
/// <see cref="ContentEntryKind.None"/>, exactly as a path that does not exist, and every later
/// look at it through the store keeps answering that nothing is there.
/// A request path that ends in <c>/</c> names a directory: when a file is at its location, the
/// mapping's <see cref="EntryKind"/> is <see cref="ContentEntryKind.None"/>, and every later
/// look through the store answers a file there as nothing (ADR-0018).
/// </remarks>
public sealed class ContentPathMapping
{
    private ContentPathMapping(
        string? location,
        ContentEntryKind entryKind,
        ContentPathRefusal refusal,
        bool isAnsweredAsAbsent,
        bool namesADirectory,
        ContentContainer? container,
        ContentCaller? caller,
        bool deniesWrites)
    {
        Container = container;
        Caller = caller;
        DeniesWrites = deniesWrites;
        Location = location;
        EntryKind = entryKind;
        Refusal = refusal;
        IsAnsweredAsAbsent = isAnsweredAsAbsent;
        NamesADirectory = namesADirectory;
    }

    /// <summary>
    /// Whether the request path was mapped to a location inside the served root.
    /// </summary>
    public bool IsMapped => Refusal == ContentPathRefusal.None;

    /// <summary>
    /// The full path, inside the served root, that the request path maps to: with every
    /// symbolic link resolved, or as joined to the root when the path is hidden;
    /// <see langword="null"/> when the request path was refused.
    /// </summary>
    public string? Location { get; }

    /// <summary>
    /// What exists at <see cref="Location"/>; <see cref="ContentEntryKind.None"/> when nothing
    /// does, the path is hidden, a file is there but the request path ended in <c>/</c>, or
    /// the request path was refused.
    /// </summary>
    public ContentEntryKind EntryKind { get; }

    /// <summary>
    /// Why the request path was refused; <see cref="ContentPathRefusal.None"/> when it was mapped.
    /// </summary>
    public ContentPathRefusal Refusal { get; }

    /// <summary>
    /// Whether the path is the reserved <c>.surl</c> folder or the store's exposure options hide
    /// it, so the store answers it as absent whatever is there, and refuses an upload to it before
    /// its folder is looked for (ADR-0031 decision 5).
    /// </summary>
    internal bool IsAnsweredAsAbsent { get; }

    /// <summary>
    /// Whether the request path ended in <c>/</c>, so only a directory answers it and a file
    /// at the location is answered as nothing.
    /// </summary>
    internal bool NamesADirectory { get; }

    /// <summary>
    /// The served root or the share the location lies in; <see langword="null"/> when the request
    /// path was refused.
    /// </summary>
    internal ContentContainer? Container { get; }

    /// <summary>
    /// The caller the lookup was made for, with its scheme; <see langword="null"/> when the
    /// request path was refused.
    /// </summary>
    internal ContentCaller? Caller { get; }

    /// <summary>
    /// Whether the caller's share access refuses every write at the location: the share grants it
    /// <see cref="ContentShareAccess.Read"/> only (ADR-0102 decision 2.2).
    /// </summary>
    internal bool DeniesWrites { get; }

    /// <summary>
    /// When the request path's last segment reached a link a peer made, the mapping of that link
    /// itself, not followed, which delete and rename act on; otherwise <see langword="null"/>.
    /// </summary>
    internal ContentPathMapping? PeerLink { get; private init; }

    /// <summary>Whether any segment of the request path was a peer-made link that was followed.</summary>
    internal bool FollowedPeerLink { get; private init; }

    /// <summary>The percent-encoded request path the peer-made links led to; <see langword="null"/> when none was
    /// followed, or more than may be.</summary>
    internal string? PathThroughPeerLinks { get; private init; }

    // The same mapping, marked as reached through a peer-made link; link is the one its last segment named.
    internal ContentPathMapping ThroughPeerLink(ContentPathMapping? link, string? pathReached = null) =>
        new(Location, EntryKind, Refusal, IsAnsweredAsAbsent, NamesADirectory, Container, Caller, DeniesWrites) { PeerLink = link, FollowedPeerLink = true, PathThroughPeerLinks = pathReached };

    internal static ContentPathMapping Mapped(string location, ContentEntryKind entryKind, bool namesADirectory, ContentContainer container, ContentCaller caller, bool deniesWrites) =>
        new(location, entryKind, ContentPathRefusal.None, isAnsweredAsAbsent: false, namesADirectory, container, caller, deniesWrites);

    internal static ContentPathMapping ReservedOrHidden(string location, ContentContainer container, ContentCaller caller, bool deniesWrites) =>
        new(location, ContentEntryKind.None, ContentPathRefusal.None, isAnsweredAsAbsent: true, namesADirectory: false, container, caller, deniesWrites);

    internal static ContentPathMapping Refused(ContentPathRefusal refusal) =>
        new(null, ContentEntryKind.None, refusal, isAnsweredAsAbsent: false, namesADirectory: false, container: null, caller: null, deniesWrites: false);
}
