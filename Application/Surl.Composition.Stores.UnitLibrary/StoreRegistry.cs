using Surl.Protocol.Abstractions;

namespace Surl.Composition.Stores;

/// <summary>
/// The stores one Surl instance holds, added by name with explicit calls and found by name or by the type of what
/// they hold (ADR-0200, decision 4). It scans nothing and uses no reflection, so it is safe under native AOT; each
/// instance owns its own registry, so many run side by side.
/// </summary>
public sealed class StoreRegistry
{
    /// <summary>The name every instance's content store of the served root is registered under, which no host's store may take.</summary>
    public static readonly StoreName ServedContentName = new("served_content");

    private readonly List<ISurlStore> stores = [];
    private readonly HashSet<StoreName> heldNames = [];

    /// <summary>Gets the registered stores, in registration order.</summary>
    public IReadOnlyList<ISurlStore> Stores => stores;

    /// <summary>Registers a store.</summary>
    /// <param name="store">The store to add.</param>
    /// <param name="isHeld">Whether the instance holds the store; a store that is not held is registered but not run.</param>
    /// <exception cref="ArgumentNullException"><paramref name="store"/> is <see langword="null"/>.</exception>
    /// <exception cref="StoreRegistrationException">
    /// The store's name is <c>default</c>, is a built-in store's (<c>served_content</c>, which every instance holds, included),
    /// or is already registered, or its folder under <c>.surl</c> is not a store name or is one a built-in store uses.
    /// </exception>
    public void Add(ISurlStore store, bool isHeld = true)
    {
        ArgumentNullException.ThrowIfNull(store);
        if (store.Name.IsWellKnown || store.Name == ServedContentName)
        {
            throw new StoreRegistrationException(store.Name, $"The store name '{store.Name.Text}' is a built-in store's.");
        }

        if (store.Name.Text.Length > 0 && StoreFolderNames.RefusalFor(store) is { } folderRefusal)
        {
            throw new StoreRegistrationException(store.Name, folderRefusal);
        }

        AddBuiltIn(store, isHeld);
    }

    /// <summary>
    /// Registers a store the composition itself provides, which may carry a built-in store's name; a host uses
    /// <see cref="Add"/>, which refuses those names.
    /// </summary>
    /// <param name="store">The store to add.</param>
    /// <param name="isHeld">Whether the instance holds the store.</param>
    /// <exception cref="StoreRegistrationException">The store's name is <c>default</c> or already registered.</exception>
    public void AddBuiltIn(ISurlStore store, bool isHeld = true)
    {
        ArgumentNullException.ThrowIfNull(store);
        var name = store.Name;
        if (name.Text.Length == 0)
        {
            throw new StoreRegistrationException(name, "A store needs a name; default(StoreName) is not one.");
        }

        if (Find(name) is not null)
        {
            throw new StoreRegistrationException(name, $"The store '{name.Text}' is registered twice.");
        }

        stores.Add(store);
        if (isHeld)
        {
            heldNames.Add(name);
        }
    }

    /// <summary>Finds a registered store by name.</summary>
    /// <param name="name">The store's name.</param>
    /// <returns>The store, or <see langword="null"/> when none is registered under the name.</returns>
    public ISurlStore? Find(StoreName name) => stores.Find(store => store.Name == name);

    /// <summary>Tells whether a registered store is held by the instance.</summary>
    /// <param name="name">The store's name.</param>
    /// <returns><see langword="true"/> when a store of that name was added as held.</returns>
    public bool IsHeld(StoreName name) => heldNames.Contains(name);

    /// <summary>
    /// Finds the instance of a held store that is a <typeparamref name="T"/>, or <see langword="null"/> when no held store is.
    /// </summary>
    /// <typeparam name="T">The type of the store's instance.</typeparam>
    /// <returns>The instance, or <see langword="null"/>.</returns>
    public T? FindHeld<T>()
        where T : class =>
        stores.Where(store => heldNames.Contains(store.Name)).Select(store => store.Instance).OfType<T>().FirstOrDefault();

    /// <summary>
    /// Finds the one registered store whose <see cref="ISurlStore.Instance"/> is a <typeparamref name="T"/>.
    /// </summary>
    /// <typeparam name="T">The type of the store, or of the domain object a built-in registration returns.</typeparam>
    /// <returns>The matching <see cref="ISurlStore.Instance"/>.</returns>
    /// <exception cref="InvalidOperationException">No registered store is a <typeparamref name="T"/>, or several are.</exception>
    public T GetStore<T>()
        where T : class
    {
        var matches = stores.Where(store => store.Instance is T).ToList();
        if (matches.Count == 0)
        {
            throw new InvalidOperationException("No registered store is of the requested type.");
        }

        if (matches.Count > 1)
        {
            var names = string.Join(", ", matches.Select(store => store.Name.Text));
            throw new InvalidOperationException($"More than one registered store is of the requested type: {names}.");
        }

        return (T)matches[0].Instance;
    }
}
