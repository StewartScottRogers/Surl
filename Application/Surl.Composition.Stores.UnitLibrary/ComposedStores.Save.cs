using Surl.Content;
using Surl.Protocol.Abstractions;

namespace Surl.Composition.Stores;

public sealed partial class ComposedStores
{
    private (IContentFileSystem FileSystem, string Root)? saveTarget;

    /// <summary>
    /// Makes <see cref="SaveAsync"/> save into <c>&lt;data directory&gt;/.surl/&lt;folder&gt;</c> over a file system; without
    /// it, as without <c>--directory</c>, nothing is saved.
    /// </summary>
    /// <param name="fileSystem">The file system the data directory is on.</param>
    /// <param name="directory">The <c>--directory</c> path, or <see langword="null"/> when every store is in memory.</param>
    /// <returns>This instance.</returns>
    public ComposedStores SavingInto(IContentFileSystem fileSystem, string? directory)
    {
        saveTarget = directory is null ? null : (fileSystem, Path.GetFullPath(directory));
        return this;
    }

    /// <summary>
    /// Saves every held store through its own <see cref="ISurlStore.SaveAsync"/> over the folder it loaded from, one at a
    /// time in <see cref="RegisteredStoreOrder"/> (ADR-0200, Amendment 2026-12-09, BL-2519). A store whose save fails, with
    /// any exception, does not stop the others (BL-2527).
    /// </summary>
    /// <param name="cancellationToken">Cancels the writes.</param>
    /// <returns>
    /// One <c>(23) Could not write &lt;store folder&gt;: &lt;reason&gt;</c> line for each store that could not be saved
    /// (BL-2529); empty when all were, or without <c>--directory</c>.
    /// </returns>
    public async Task<IReadOnlyList<string>> SaveAsync(CancellationToken cancellationToken)
    {
        if (saveTarget is not { } target)
        {
            return [];
        }

        List<string> failures = [];
        foreach (var store in heldStores)
        {
            var folder = ContentFileSystemStoreFolder.ForStore(target.FileSystem, target.Root, store.FolderName ?? store.Name.Text, isDurable: true);
            try
            {
                await store.SaveAsync(folder, cancellationToken);
            }
            catch (Exception failure)
            {
                // Any failure, not only a file error: a host's own store may throw anything, and the others must still save.
                failures.Add($"({(int)SurlExitCode.CouldNotWriteFile}) Could not write {folder.Description}: {failure.Message}");
            }
        }

        return failures;
    }
}
