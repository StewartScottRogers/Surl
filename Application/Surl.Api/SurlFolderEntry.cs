namespace Surl.Api;

/// <summary>One child of a folder, as <see cref="SurlServerFiles.ListAsync"/> reads it.</summary>
/// <param name="Name">The child's name.</param>
/// <param name="IsFolder">Whether it is a folder; otherwise a file.</param>
/// <param name="ByteCount">A file's size; <see langword="null"/> for a folder.</param>
public sealed record SurlFolderEntry(string Name, bool IsFolder, long? ByteCount)
{
    /// <summary>Whether the child is a file marked read-only (ADR-0198, decision 6); always <see langword="false"/> for a folder.</summary>
    public bool IsReadOnly { get; init; }

    /// <summary>The child's owner ID, 0 until set (ADR-0241, decision 2).</summary>
    public uint OwnerId { get; init; }

    /// <summary>The child's group ID, 0 until set (ADR-0241, decision 2).</summary>
    public uint GroupId { get; init; }
}
