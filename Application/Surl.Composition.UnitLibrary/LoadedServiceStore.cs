using Surl.Protocol.Abstractions;

namespace Surl.Composition;

/// <summary>
/// A built-in store the start loads before any listener binds (ADR-0200, decisions 3 and 4), registered in the
/// instance's <see cref="StoreRegistry"/> so the load order is derived from what each store declares. Its
/// <see cref="LoadAsync"/> loads the store through its registration's own load over the store's folder, which for the mail store and the bus is the data directory's own
/// files, so the loaded store keeps saving to them; it holds what that made as its <see cref="ISurlStore.Instance"/>.
/// It is never reset, snapshotted or saved: the registry <see cref="ComposedStores"/> is built from holds a separate store of the same name for that.
/// </summary>
/// <typeparam name="T">The domain object the load makes.</typeparam>
/// <param name="name">The store's name.</param>
/// <param name="loadsAfter">The stores loaded before this one.</param>
/// <param name="loadAsync">Makes the object over the folders it is given, or says why it cannot be made.</param>
/// <param name="folderName">The folder under <c>.surl</c> the store loads from; the store's name when <see langword="null"/>.</param>
internal sealed class LoadedServiceStore<T>(
    StoreName name,
    IReadOnlyList<StoreName> loadsAfter,
    Func<StoreLoadContext, CancellationToken, Task<(T? Value, string? FailureMessage)>> loadAsync,
    string? folderName = null) : ISurlStore
    where T : class
{
    private T? loaded;

    /// <summary>Makes the store over an object that is already made, so loading it has nothing to do.</summary>
    /// <param name="name">The store's name.</param>
    /// <param name="loadsAfter">The stores loaded before this one.</param>
    /// <param name="instance">The object the store holds.</param>
    public LoadedServiceStore(StoreName name, IReadOnlyList<StoreName> loadsAfter, T instance)
        : this(name, loadsAfter, (_, _) => Task.FromResult<(T?, string?)>((instance, null))) => loaded = instance;

    /// <inheritdoc />
    public StoreName Name => name;

    /// <inheritdoc />
    public IReadOnlyList<StoreName> Dependencies => [];

    /// <inheritdoc />
    public IReadOnlyList<StoreName> LoadsAfter => loadsAfter;

    /// <inheritdoc />
    public IReadOnlyList<StoreAgreement> Agreements => [];

    /// <inheritdoc />
    public string? FolderName => folderName;

    /// <summary>Gets what the load made once it has run; the store itself before then, so it matches no requested type.</summary>
    object ISurlStore.Instance => loaded ?? (object)this;

    /// <inheritdoc />
    /// <exception cref="NotSupportedException">Always: a separate store of the same name resets it.</exception>
    public Task ResetAsync(CancellationToken cancellationToken) =>
        throw new NotSupportedException($"The {name.Text} store is reset by the separate store of the same name in the registry ComposedStores is built from.");

    /// <inheritdoc />
    /// <exception cref="NotSupportedException">Always: a separate store of the same name snapshots it.</exception>
    public Task<StoreSnapshot> TakeSnapshotAsync(long remainingBytes, CancellationToken cancellationToken) =>
        throw new NotSupportedException($"The {name.Text} store is snapshotted by the separate store of the same name in the registry ComposedStores is built from.");

    /// <inheritdoc />
    /// <exception cref="ServiceStateLoadException">The store cannot be loaded; its message is the start's refusal text.</exception>
    public async Task LoadAsync(StoreLoadContext context, CancellationToken cancellationToken)
    {
        var (value, failureMessage) = await loadAsync(context, cancellationToken);
        loaded = value ?? throw new ServiceStateLoadException(failureMessage!);
    }

    /// <inheritdoc />
    public Task SaveAsync(IStoreFolder folder, CancellationToken cancellationToken) => Task.CompletedTask;
}
