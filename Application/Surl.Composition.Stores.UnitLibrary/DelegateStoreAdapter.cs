using Surl.Protocol.Abstractions;

namespace Surl.Composition.Stores;

/// <summary>
/// Adapts a store's reset and snapshot delegates to an <see cref="ISurlStore"/> (ADR-0124, decision 3; ADR-0200,
/// decisions 2 and 3). The small built-in stores with no class of their own use it: the AMQP 0-9-1 exchanges, the
/// Kafka producers, the sessions (MQTT 5, OCI tokens, MCP), the uploads (S3, Azure Storage, Google Cloud Storage, OCI)
/// and, through <see cref="SameNameStores"/>, the one store several of those join into. The larger built-ins (content,
/// mail, bus, accounts, the LDAP directory, the Redis keyspace, the DNS zones) are <see cref="ISurlStore"/> classes of
/// their own. The adapter has no <see cref="FolderName"/>, and its load does nothing, since these stores are
/// never persisted; its save does nothing unless <see cref="SaveIntoAsync"/> is set.
/// </summary>
/// <param name="store">The name of the store the adapter stands for.</param>
/// <param name="resetAsync">Returns the store to its configured state; throws an
/// <see cref="InvalidOperationException"/> to refuse, such as a store on disk.</param>
/// <param name="takeSnapshotAsync">Takes the store's snapshot, given the bytes still free under
/// <c>ComposedStores.MaxSnapshotBytes</c>; throws an <see cref="InvalidOperationException"/> to
/// refuse.</param>
public sealed class DelegateStoreAdapter(
    StoreName store,
    Func<CancellationToken, Task> resetAsync,
    Func<long, CancellationToken, Task<TakenSnapshot>> takeSnapshotAsync) : ISurlStore
{
    /// <inheritdoc />
    public StoreName Name => store;

    /// <summary>
    /// The stores that come before this one in every order. Unless a caller sets it, every built-in store before
    /// <c>store</c> in <see cref="BuiltInStoreOrder"/> (none for a name that is not a built-in's).
    /// </summary>
    public IReadOnlyList<StoreName> Dependencies { get; init; } = BuiltInStoreOrder.Before(store);

    /// <inheritdoc />
    public IReadOnlyList<StoreName> LoadsAfter { get; init; } = [];

    /// <inheritdoc />
    public IReadOnlyList<StoreAgreement> Agreements { get; init; } = [];

    /// <inheritdoc />
    public IReadOnlyList<StoreOperation> Operations { get; init; } = [];

    /// <summary>The domain object a typed member finds through the registry (<see cref="StoreRegistry.GetStore{T}"/>); the adapter itself when none.</summary>
    public object? Subject { get; init; }

    object ISurlStore.Instance => Subject ?? this;

    /// <summary>
    /// What <see cref="SaveAsync"/>, the stop's save point, runs; nothing when unset. The MQTT 5 sessions store
    /// publishes its pending Wills here (ADR-0093 Amendment 2026-12-22).
    /// </summary>
    public Func<IStoreFolder, CancellationToken, Task>? SaveIntoAsync { get; init; }

    /// <inheritdoc />
    public string? FolderName => null;

    /// <inheritdoc />
    public Task ResetAsync(CancellationToken cancellationToken) => resetAsync(cancellationToken);

    /// <inheritdoc />
    public async Task<StoreSnapshot> TakeSnapshotAsync(long remainingBytes, CancellationToken cancellationToken)
    {
        var taken = await takeSnapshotAsync(remainingBytes, cancellationToken);
        return new StoreSnapshot(taken.ByteCount, taken.RestoreAsync);
    }

    /// <inheritdoc />
    public Task LoadAsync(StoreLoadContext context, CancellationToken cancellationToken) => Task.CompletedTask;

    /// <inheritdoc />
    public Task SaveAsync(IStoreFolder folder, CancellationToken cancellationToken) =>
        SaveIntoAsync?.Invoke(folder, cancellationToken) ?? Task.CompletedTask;
}
