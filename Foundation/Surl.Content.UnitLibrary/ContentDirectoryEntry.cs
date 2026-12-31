namespace Surl.Content;

/// <summary>
/// One entry of a directory the content store listed: its name, whether it is a file or a
/// directory, a file's length, and when it was last written.
/// </summary>
/// <param name="Name">The entry's name inside the listed directory, as the file system spells
/// it; for a symbolic link, the link's own name.</param>
/// <param name="Kind"><see cref="ContentEntryKind.File"/> or
/// <see cref="ContentEntryKind.Directory"/>; for a symbolic link, the kind of its final
/// target.</param>
/// <param name="Length">A file's length in bytes; <see langword="null"/> for a
/// directory.</param>
/// <param name="LastModifiedUtc">When the entry (a symbolic link's final target) was last
/// written, in UTC.</param>
public sealed record ContentDirectoryEntry(string Name, ContentEntryKind Kind, long? Length, DateTimeOffset LastModifiedUtc)
{
    /// <summary>
    /// Whether the entry is a read-only file (ADR-0198 decision 5); <see langword="false"/> for a
    /// writable file and for every directory.
    /// </summary>
    public bool IsReadOnly { get; init; }

    /// <summary>
    /// The entry's owner ID, a record of the content store's own and never the host's; 0 until set
    /// (ADR-0241 decision 2).
    /// </summary>
    public uint OwnerId { get; init; }

    /// <summary>The entry's group ID, as <see cref="OwnerId"/> is its owner's.</summary>
    public uint GroupId { get; init; }

    /// <summary>
    /// Whether the name is a link a peer made (ADR-0242): a listing then carries its target's kind,
    /// length and time, and a walk of the store never descends it.
    /// </summary>
    public bool IsPeerLink { get; init; }
}
