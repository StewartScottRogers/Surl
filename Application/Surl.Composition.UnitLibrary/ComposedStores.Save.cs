using Surl.Content;
using Surl.Protocol.Abstractions;

namespace Surl.Composition;

public sealed partial class ComposedStores
{
    private IContentFileSystem? dataDirectoryFileSystem;
    private string? dataDirectory;

    /// <summary>
    /// Makes <see cref="SaveAsync"/> save into <c>&lt;data directory&gt;/.surl/&lt;folder&gt;</c> over a file system; without
    /// it, as without <c>--directory</c>, nothing is saved.
    /// </summary>
    /// <param name="fileSystem">The file system the data directory is on.</param>
    /// <param name="directory">The <c>--directory</c> path, or <see langword="null"/> when every store is in memory.</param>
    /// <returns>This instance.</returns>
    internal ComposedStores SavingInto(IContentFileSystem fileSystem, string? directory)
    {
        dataDirectoryFileSystem = fileSystem;
        dataDirectory = directory;
        return this;
    }

    /// <summary>
    /// Saves every held store through its own <see cref="ISurlStore.SaveAsync"/> over the folder it loaded from, one at a
    /// time in <see cref="RegisteredStoreOrder"/> (ADR-0200, Amendment 2026-12-09, BL-2519). A store whose save fails with
    /// an I/O or access error does not stop the others.
    /// </summary>
    /// <param name="cancellationToken">Cancels the writes.</param>
    /// <returns>One message for each store that could not be saved; empty when all were, or without <c>--directory</c>.</returns>
    internal async Task<IReadOnlyList<string>> SaveAsync(CancellationToken cancellationToken)
    {
        if (dataDirectoryFileSystem is null || dataDirectory is null)
        {
            return [];
        }

        var root = Path.GetFullPath(dataDirectory);
        List<string> failures = [];
        foreach (var store in controls)
        {
            var folder = ContentFileSystemStoreFolder.ForStore(dataDirectoryFileSystem, root, store.FolderName ?? store.Name.Text, isDurable: true);
            try
            {
                await store.SaveAsync(folder, cancellationToken);
            }
            catch (Exception failure) when (failure is IOException or UnauthorizedAccessException)
            {
                failures.Add($"Could not save the {store.Name.Text} store in {folder.Description}: {failure.Message}");
            }
        }

        return failures;
    }
}
