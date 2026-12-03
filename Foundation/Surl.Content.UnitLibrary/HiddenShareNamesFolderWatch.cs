namespace Surl.Content;

/// <summary>
/// Keeps the served root's last write time telling a hidden share's name from a missing one
/// (ADR-0194 Amendment 2): a change at a hidden name happens inside <c>.surl/hidden-share-names</c>,
/// so a file system that stamps a directory when an entry in it changes stamps that folder, not the
/// root, where a change at a missing name stamps the root.
/// </summary>
/// <remarks>
/// A change is watched by reading the folder's last write time before and after it; when the file
/// system moved it, the root is given the same time. A file system that never changes a
/// directory's time on its own (the in-memory one) shows no movement, so the root is left alone there,
/// as it is for a missing name. A time that cannot be read or set is left as it is, never thrown.
/// </remarks>
internal sealed class HiddenShareNamesFolderWatch(IContentFileSystem fileSystem, string servedRoot, string hiddenShareNamesFolder)
{
    /// <summary>
    /// The folder's last write time now, or null when it does not exist or cannot be read.
    /// </summary>
    /// <returns>The time to hand to <see cref="TouchRootIfChangedFrom"/>.</returns>
    internal DateTimeOffset? ReadFolderTime()
    {
        try
        {
            return fileSystem.GetEntryKind(hiddenShareNamesFolder) == ContentEntryKind.Directory
                ? fileSystem.GetLastWriteTimeUtc(hiddenShareNamesFolder)
                : null;
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or NotSupportedException)
        {
            return null;
        }
    }

    /// <summary>
    /// Gives the served root the folder's last write time when it differs from <paramref name="before"/>.
    /// </summary>
    /// <param name="before">What <see cref="ReadFolderTime"/> answered before the change.</param>
    internal void TouchRootIfChangedFrom(DateTimeOffset? before)
    {
        DateTimeOffset? after = ReadFolderTime();
        if (before is not { } was || after is not { } now || now == was)
        {
            return;
        }

        try
        {
            fileSystem.SetLastWriteTimeUtc(servedRoot, now);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or NotSupportedException)
        {
            // A root whose time cannot be set keeps the one it has.
        }
    }
}
