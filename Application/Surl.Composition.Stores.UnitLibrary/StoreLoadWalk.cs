using Surl.Content;
using Surl.Protocol.Abstractions;

namespace Surl.Composition.Stores;

/// <summary>
/// Loads the stores of one instance's <see cref="StoreRegistry"/> in the order <see cref="StoreOrdering.DeriveLoadOrder"/>
/// derives (ADR-0200, decision 3), stopping at the first that cannot be loaded. It remembers which stores it has
/// loaded, so a second walk after more stores are registered (the AMQP 0-9-1 exchanges, which exist only once the
/// servers are composed) loads only those.
/// </summary>
/// <param name="registry">The instance's stores.</param>
/// <param name="fileSystem">The file system the data directory is read through.</param>
/// <param name="dataDirectory">The <c>--directory</c> path, or <see langword="null"/> when every store starts in memory.</param>
public sealed class StoreLoadWalk(StoreRegistry registry, IContentFileSystem fileSystem, string? dataDirectory)
{
    private readonly HashSet<StoreName> loaded = [];

    /// <summary>Loads each registered store not yet loaded, in the derived order.</summary>
    /// <param name="cancellationToken">Cancels the reads.</param>
    /// <returns>
    /// <see langword="null"/> when every store loaded, or the message after the <c>surl: </c> prefix: <c>(37) Could not
    /// read ...</c> for the first store whose files cannot be read, <c>(2) ...</c> for what its registration or options
    /// refuse (a store naming one that is not registered, a cycle, or a mail route).
    /// </returns>
    public async Task<string?> RunAsync(CancellationToken cancellationToken)
    {
        IReadOnlyList<ISurlStore> order;
        try
        {
            order = StoreOrdering.DeriveLoadOrder(registry.Stores);
        }
        catch (StoreRegistrationException failure)
        {
            return $"(2) {failure.Message}";
        }

        foreach (var store in order.Where(store => !loaded.Contains(store.Name)))
        {
            try
            {
                await store.LoadAsync(ContextFor(store), cancellationToken);
            }
            catch (ServiceStateLoadException failure)
            {
                return failure.Message;
            }
            catch (StoreLoadException failure)
            {
                return $"(37) {failure.Message}";
            }
            catch (Exception failure) when (failure is IOException or UnauthorizedAccessException)
            {
                // A store's own load that lets a file error out: no file is known, so the store's folder is named.
                return $"(37) Could not read {ContextFor(store).Folder.Description}: {failure.Message}";
            }

            loaded.Add(store.Name);
        }

        return null;
    }

    private StoreLoadContext ContextFor(ISurlStore store)
    {
        var isDurable = dataDirectory is not null;
        var root = isDurable ? Path.GetFullPath(dataDirectory!) : InMemoryContentFileSystem.RootPath;
        return new StoreLoadContext(
            ContentFileSystemStoreFolder.ForStore(fileSystem, root, store.FolderName ?? store.Name.Text, isDurable),
            ContentFileSystemStoreFolder.ForStateRoot(fileSystem, root, isDurable));
    }
}
