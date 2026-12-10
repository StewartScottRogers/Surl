namespace Surl.Protocol.Abstractions;

/// <summary>
/// A shared store a protocol server's data lives in, which Surl resets, snapshots, restores, loads from disk and
/// saves to disk by name (ADR-0200, decision 2). One instance per Surl instance: a store holds no static state.
/// </summary>
/// <remarks>
/// A store refuses with <see cref="InvalidOperationException"/>; the composition wraps it in an exception that names
/// the store. A store whose <see cref="FolderName"/> is not <see langword="null"/> and that was loaded from a durable
/// <see cref="IStoreFolder"/> refuses <see cref="ResetAsync"/>, <see cref="TakeSnapshotAsync"/> and its restore with
/// "The &lt;name&gt; store is on disk under &lt;Description&gt;, so it is never reset, snapshotted or restored."
/// </remarks>
public interface ISurlStore
{
    /// <summary>Gets the store's name, which keys it in every registry, filter and event.</summary>
    StoreName Name { get; }

    /// <summary>
    /// Gets the stores that must come before this one in every order: load, reset, snapshot and restore.
    /// </summary>
    IReadOnlyList<StoreName> Dependencies { get; }

    /// <summary>Gets the stores that must load before this one; it orders loading only.</summary>
    IReadOnlyList<StoreName> LoadsAfter { get; }

    /// <summary>
    /// Gets the relationships this store declares with partner stores, which the composition runs once after a reset
    /// or a restore reached exactly one of the two.
    /// </summary>
    IReadOnlyList<StoreAgreement> Agreements { get; }

    /// <summary>
    /// Gets the name of the folder under <c>.surl</c> the store persists to, or <see langword="null"/> when the store
    /// is never persisted.
    /// </summary>
    string? FolderName { get; }

    /// <summary>
    /// Returns the store to the state it had at start. It publishes what ADR-0124 decision 3 says for the store and
    /// never consults the fault plan.
    /// </summary>
    /// <param name="cancellationToken">Cancels the reset.</param>
    Task ResetAsync(CancellationToken cancellationToken);

    /// <summary>Takes a snapshot of what the store holds.</summary>
    /// <param name="remainingBytes">The bytes still free under the snapshot limit.</param>
    /// <param name="cancellationToken">Cancels the snapshot.</param>
    /// <returns>The bytes held and the restore that puts back exactly what was taken.</returns>
    Task<StoreSnapshot> TakeSnapshotAsync(long remainingBytes, CancellationToken cancellationToken);

    /// <summary>
    /// Loads the store's persisted state. A malformed file throws <see cref="StoreLoadException"/>.
    /// </summary>
    /// <param name="context">The folders to read from.</param>
    /// <param name="cancellationToken">Cancels the load.</param>
    Task LoadAsync(StoreLoadContext context, CancellationToken cancellationToken);

    /// <summary>Saves the store's state into its folder.</summary>
    /// <param name="folder">The store's own folder.</param>
    /// <param name="cancellationToken">Cancels the save.</param>
    Task SaveAsync(IStoreFolder folder, CancellationToken cancellationToken);

    /// <summary>
    /// Gets the seed, read and list operations this store describes as data, so a host serves it without knowing it
    /// (ADR-0200, decision 5); an empty list, the default, describes none. Names are unique in the store. An
    /// implementation of a <see cref="StoreOperationKind.Seed"/> operation never consults the fault plan and
    /// publishes <c>Seeded</c> (ADR-0124, decision 3); a <see cref="StoreOperationKind.Read"/> or
    /// <see cref="StoreOperationKind.List"/> operation publishes nothing (ADR-0164, decision 3).
    /// </summary>
    IReadOnlyList<StoreOperation> Operations => [];

    /// <summary>
    /// Gets the object <c>GetStore&lt;T&gt;()</c> matches against <c>T</c>: the store itself unless a registration
    /// wraps a domain object.
    /// </summary>
    object Instance => this;
}
