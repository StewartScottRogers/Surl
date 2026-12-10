using Surl.Protocol.Abstractions;

namespace Surl.Composition.Stores;

/// <summary>
/// Derives the order to load, reset, snapshot and restore the registered stores from the dependencies each one
/// declares (ADR-0200, decision 3): a stable topological sort over registration order.
/// </summary>
public static class StoreOrdering
{
    /// <summary>
    /// Orders the stores for reset, snapshot and restore: each store after its <see cref="ISurlStore.Dependencies"/>.
    /// </summary>
    /// <param name="stores">The registered stores, in registration order.</param>
    /// <returns>The stores, dependencies first; stores nothing orders stay in registration order.</returns>
    /// <exception cref="StoreRegistrationException">The dependencies form a cycle or name an unregistered store.</exception>
    public static IReadOnlyList<ISurlStore> DeriveResetOrder(IReadOnlyList<ISurlStore> stores) =>
        Derive(stores, store => store.Dependencies);

    /// <summary>
    /// Orders the stores for loading: each store after its <see cref="ISurlStore.Dependencies"/> and its
    /// <see cref="ISurlStore.LoadsAfter"/>.
    /// </summary>
    /// <param name="stores">The registered stores, in registration order.</param>
    /// <returns>The stores, what they wait for first; stores nothing orders stay in registration order.</returns>
    /// <exception cref="StoreRegistrationException">The declarations form a cycle or name an unregistered store.</exception>
    public static IReadOnlyList<ISurlStore> DeriveLoadOrder(IReadOnlyList<ISurlStore> stores) =>
        Derive(stores, store => [.. store.Dependencies, .. store.LoadsAfter]);

    private static List<ISurlStore> Derive(
        IReadOnlyList<ISurlStore> stores,
        Func<ISurlStore, IReadOnlyList<StoreName>> waitsFor)
    {
        RefuseUnknownDependencies(stores, waitsFor);
        var registered = stores.Select(store => store.Name).ToHashSet();
        var taken = new HashSet<StoreName>();
        var ordered = new List<ISurlStore>(stores.Count);
        var remaining = stores.ToList();
        while (remaining.Count > 0)
        {
            var next = remaining.FirstOrDefault(store => waitsFor(store).All(name => taken.Contains(name) || !registered.Contains(name)));
            if (next is null)
            {
                throw CycleAmong(remaining, waitsFor);
            }

            taken.Add(next.Name);
            ordered.Add(next);
            remaining.Remove(next);
        }

        return ordered;
    }

    private static void RefuseUnknownDependencies(
        IReadOnlyList<ISurlStore> stores,
        Func<ISurlStore, IReadOnlyList<StoreName>> waitsFor)
    {
        var registered = stores.Select(store => store.Name).ToHashSet();
        foreach (var store in stores)
        {
            foreach (var name in waitsFor(store).Where(name => !registered.Contains(name) && !BuiltInStoreOrder.IsOptional(name)))
            {
                throw new StoreRegistrationException(
                    store.Name,
                    $"The store '{store.Name}' depends on '{name}', which no store registers.");
            }
        }
    }

    private static StoreRegistrationException CycleAmong(
        List<ISurlStore> stuck,
        Func<ISurlStore, IReadOnlyList<StoreName>> waitsFor)
    {
        // Every store left is in a cycle or waits on one; a store nothing left waits for waits on a cycle only.
        var inCycle = stuck;
        while (inCycle.Find(store => !inCycle.Any(other => waitsFor(other).Contains(store.Name))) is { } downstream)
        {
            inCycle = inCycle.Where(store => store != downstream).ToList();
        }

        var names = string.Join(", ", inCycle.Select(store => store.Name.Text));
        return new StoreRegistrationException(
            inCycle[0].Name,
            $"The stores depend on each other in a cycle: {names}.");
    }
}
