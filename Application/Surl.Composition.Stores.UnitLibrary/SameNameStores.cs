using Surl.Protocol.Abstractions;

namespace Surl.Composition.Stores;

/// <summary>
/// Joins the stores that share one <see cref="StoreName"/> into the one store an instance holds under it,
/// since <c>ComposedStores</c> finds a store by name (ADR-0167, decision 3): the
/// <see cref="StoreKind.Uploads"/> store (the uploads of the S3, Azure Storage, Google Cloud Storage
/// and OCI registry servers) and the <see cref="StoreKind.Sessions"/> store (MQTT 5 sessions, OCI
/// registry tokens, and the MCP server's OAuth state and HTTP sessions).
/// </summary>
public static class SameNameStores
{
    /// <summary>
    /// Combines <paramref name="stores"/> into one store that describes the operations of each, in the order
    /// given, and whose reset, snapshot, restore and save run
    /// each in that order; one that throws stops those after it.
    /// </summary>
    /// <param name="name">The combined store's name, which every store given is expected to
    /// have; this is not checked.</param>
    /// <param name="stores">The stores; null ones, for a server not composed, are left out.</param>
    /// <returns><see langword="null"/> when none is given; the only one given, unchanged; otherwise a
    /// new store whose snapshot holds the sum of their bytes. Each is offered the same free bytes, and
    /// the sum is not bounded here.</returns>
    public static ISurlStore? Combine(StoreName name, params ISurlStore?[] stores)
    {
        ISurlStore[] present = [.. stores.OfType<ISurlStore>()];

        return present.Length switch
        {
            0 => null,
            1 => present[0],
            _ => new DelegateStoreAdapter(
                name,
                async cancellationToken =>
                {
                    foreach (var store in present)
                    {
                        await store.ResetAsync(cancellationToken);
                    }
                },
                async (freeBytes, cancellationToken) => await TakeAllAsync(name, present, freeBytes, cancellationToken))
            {
                Operations = [.. present.SelectMany(store => store.Operations)],
                SaveIntoAsync = (folder, cancellationToken) => SaveAllAsync(present, folder, cancellationToken),
            },
        };
    }

    private static async Task SaveAllAsync(ISurlStore[] present, IStoreFolder folder, CancellationToken cancellationToken)
    {
        foreach (var store in present)
        {
            await store.SaveAsync(folder, cancellationToken);
        }
    }

    private static async Task<TakenSnapshot> TakeAllAsync(StoreName name, ISurlStore[] present, long freeBytes, CancellationToken cancellationToken)
    {
        List<StoreSnapshot> taken = [];
        foreach (var store in present)
        {
            taken.Add(await store.TakeSnapshotAsync(freeBytes, cancellationToken));
        }

        return new TakenSnapshot(
            name,
            taken.Sum(snapshot => snapshot.ByteCount),
            async restoreCancellation =>
            {
                foreach (var snapshot in taken)
                {
                    await snapshot.RestoreAsync(restoreCancellation);
                }
            });
    }
}
