namespace Surl.Composition.Stores;

/// <summary>One child of a folder in the content store.</summary>
/// <param name="Name">The child's name, without its path.</param>
/// <param name="IsFolder">Whether the child is a folder; otherwise it is a file.</param>
/// <param name="ByteCount">A file's size in bytes; <see langword="null"/> for a folder.</param>
public sealed record ComposedFolderEntry(string Name, bool IsFolder, long? ByteCount)
{
    /// <summary>Whether the child is a file marked read-only; always <see langword="false"/> for a folder.</summary>
    public bool IsReadOnly { get; init; }

    /// <summary>The child's owner ID, 0 until set (ADR-0241 decision 2).</summary>
    public uint OwnerId { get; init; }

    /// <summary>The child's group ID, 0 until set (ADR-0241 decision 2).</summary>
    public uint GroupId { get; init; }
}
