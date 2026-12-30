namespace Surl.Content;

/// <summary>
/// The kind, a file's length and the last write time of a file or a directory in the served
/// root, as <see cref="ContentStore.GetEntryStatus(ContentPathMapping)"/> reports them.
/// </summary>
/// <param name="Kind"><see cref="ContentEntryKind.File"/> or
/// <see cref="ContentEntryKind.Directory"/>.</param>
/// <param name="Length">A file's length in bytes; <see langword="null"/> for a
/// directory.</param>
/// <param name="LastModifiedUtc">When the entry was last written, in UTC.</param>
public sealed record ContentEntryStatus(ContentEntryKind Kind, long? Length, DateTimeOffset LastModifiedUtc)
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
}
