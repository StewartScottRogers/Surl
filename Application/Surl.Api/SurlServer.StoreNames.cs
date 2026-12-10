using Surl.Protocol.Abstractions;

namespace Surl.Api;

public sealed partial class SurlServer
{
    /// <summary>
    /// Resets the stores named by <paramref name="stores"/>, like <see cref="ResetAsync(IReadOnlyCollection{StoreKind}, CancellationToken)"/>
    /// but naming any store by its <see cref="StoreName"/>, one no <see cref="StoreKind"/> member names included
    /// (ADR-0200, decision 1).
    /// </summary>
    /// <param name="stores">The stores, at least one, each held by the server.</param>
    /// <param name="cancellationToken">Cancels a wait for the content store or for an object server's uploads.</param>
    /// <returns>A task that completes once every named store is reset.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="stores"/> is null.</exception>
    /// <exception cref="ArgumentException"><paramref name="stores"/> is empty.</exception>
    /// <exception cref="InvalidOperationException">The server does not hold a named store
    /// (<c>calendar: This instance does not hold this store.</c>), and nothing is changed; or a store refused.</exception>
    public Task ResetAsync(IReadOnlyCollection<StoreName> stores, CancellationToken cancellationToken = default) =>
        composedServing.Stores.ResetAsync(stores, cancellationToken);

    /// <summary>
    /// Takes an in-memory copy of the stores named by <paramref name="stores"/>, like
    /// <see cref="SnapshotAsync(IReadOnlyCollection{StoreKind}, CancellationToken)"/> but naming any store by its
    /// <see cref="StoreName"/>; <see cref="SurlSnapshot.StoreNames"/> lists them.
    /// </summary>
    /// <param name="stores">The stores, at least one, each held by the server.</param>
    /// <param name="cancellationToken">Cancels the wait for the content store.</param>
    /// <returns>The snapshot.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="stores"/> is null.</exception>
    /// <exception cref="ArgumentException"><paramref name="stores"/> is empty.</exception>
    /// <exception cref="InvalidOperationException">The server does not hold a named store, or a store refused.</exception>
    public async Task<SurlSnapshot> SnapshotAsync(
        IReadOnlyCollection<StoreName> stores, CancellationToken cancellationToken = default) =>
        new(this, await composedServing.Stores.TakeSnapshotAsync(stores, cancellationToken));

    /// <summary>
    /// Puts back the stores named by <paramref name="stores"/> from <paramref name="snapshot"/>, like
    /// <see cref="RestoreAsync(SurlSnapshot, IReadOnlyCollection{StoreKind}, CancellationToken)"/> but naming any store
    /// by its <see cref="StoreName"/>.
    /// </summary>
    /// <param name="snapshot">A snapshot this server took.</param>
    /// <param name="stores">The stores, at least one, each held by the server and the snapshot.</param>
    /// <param name="cancellationToken">Cancels the wait for the content store.</param>
    /// <returns>A task that completes once every named store is restored.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="snapshot"/> or <paramref name="stores"/> is null.</exception>
    /// <exception cref="ArgumentException"><paramref name="stores"/> is empty, or <paramref name="snapshot"/> was
    /// taken by another server.</exception>
    /// <exception cref="InvalidOperationException">The server or the snapshot does not hold a named store, or a store refused.</exception>
    public Task RestoreAsync(
        SurlSnapshot snapshot, IReadOnlyCollection<StoreName> stores, CancellationToken cancellationToken = default)
    {
        ThrowIfNotTakenByThisServer(snapshot);
        return composedServing.Stores.RestoreAsync(snapshot.ComposedSnapshot, stores, cancellationToken);
    }
}
