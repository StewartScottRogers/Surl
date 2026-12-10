using Surl.Protocol.Abstractions;

namespace Surl.Composition;

/// <summary>
/// One store's entry in a <see cref="ComposedStores"/> registration list (ADR-0124, decision 3): how
/// to reset it and how to take its snapshot, which carries its own restore. A whole-instance reset,
/// snapshot and restore walk the list in order, so a new store joins all three by one entry. The entry
/// is an <see cref="ISurlStore"/> (ADR-0200, decisions 2 and 3): the built-in stores are registered
/// through the same contract a test's own store is, and declare their <see cref="LoadsAfter"/> and
/// <see cref="Agreements"/> on it. A built-in is never persisted yet, so it has no
/// <see cref="FolderName"/> and its load and save do nothing.
/// </summary>
/// <param name="store">The store this entry controls.</param>
/// <param name="resetAsync">Returns the store to its configured state; throws an
/// <see cref="InvalidOperationException"/> to refuse, such as a store on disk.</param>
/// <param name="takeSnapshotAsync">Takes the store's snapshot, given the bytes still free under
/// <see cref="ComposedStores.MaxSnapshotBytes"/>; throws an <see cref="InvalidOperationException"/> to
/// refuse.</param>
internal sealed class ComposedStoreRegistration(
    StoreName store,
    Func<CancellationToken, Task> resetAsync,
    Func<long, CancellationToken, Task<TakenSnapshot>> takeSnapshotAsync) : ISurlStore
{
    /// <inheritdoc />
    public StoreName Name => store;

    /// <inheritdoc />
    public IReadOnlyList<StoreName> Dependencies { get; init; } = BuiltInStoreOrder.Before(store);

    /// <inheritdoc />
    public IReadOnlyList<StoreName> LoadsAfter { get; init; } = [];

    /// <inheritdoc />
    public IReadOnlyList<StoreAgreement> Agreements { get; init; } = [];

    /// <inheritdoc />
    public IReadOnlyList<StoreOperation> Operations { get; init; } = [];

    /// <summary>The store this registration controls, when a typed member finds it through the registry; the registration itself when none.</summary>
    public object? Subject { get; init; }

    object ISurlStore.Instance => Subject ?? this;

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
    public Task SaveAsync(IStoreFolder folder, CancellationToken cancellationToken) => Task.CompletedTask;
}
