using Surl.Protocol.Abstractions;

namespace Surl.Composition.Stores;

/// <summary>
/// A store a host adds beside the built-in stores, such as a test's own <c>calendar</c> (ADR-0200, decision 4). It joins
/// the instance's <see cref="StoreRegistry"/> after the built-ins, is loaded, reset, snapshotted and restored with them
/// in the place its declared dependencies derive, and a host's own protocol server reaches it through
/// <see cref="IAdditionalStoreServices.GetStore{T}"/>.
/// </summary>
/// <param name="Name">The store's name, which is not a built-in store's and is not another additional store's.</param>
/// <param name="Create">
/// Creates the store, given the services composed so far; it runs after the built-in stores are loaded and before any
/// additional protocol server is created, in the order the host lists the stores. The store it makes has the name
/// <paramref name="Name"/>.
/// </param>
public sealed record AdditionalStore(StoreName Name, Func<IAdditionalStoreServices, ISurlStore> Create)
{
    /// <summary>Creates the store and adds it to <paramref name="registry"/>.</summary>
    /// <param name="registry">The instance's stores.</param>
    /// <param name="services">The services composed so far.</param>
    /// <returns>The store that was added.</returns>
    /// <exception cref="StoreRegistrationException">
    /// The name is a built-in store's or is registered twice, or the factory made a store with another name.
    /// </exception>
    public ISurlStore AddTo(StoreRegistry registry, IAdditionalStoreServices services)
    {
        var store = Create(services);
        if (store.Name != Name)
        {
            throw new StoreRegistrationException(Name, $"The store '{Name.Text}' was created with the name '{store.Name.Text}'.");
        }

        registry.Add(store);
        // served_content is registered for the servers alone; the registry the stores are reset from does not hold it, so a
        // dependency on it would pass this registry and fail there.
        if (store.Dependencies.Concat(store.LoadsAfter).Contains(StoreRegistry.ServedContentName))
        {
            throw new StoreRegistrationException(
                Name, $"The store '{Name.Text}' depends on '{StoreRegistry.ServedContentName.Text}', which no store registers.");
        }

        return store;
    }
}
