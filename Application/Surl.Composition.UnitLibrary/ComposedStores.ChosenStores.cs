using Surl.Protocol.Abstractions;

namespace Surl.Composition;

// Reset, snapshot and restore of a chosen set of stores (ADR-0195 decisions 2, 3 and 8), and the one step every
// reset and restore runs a store through, which keeps the mail store agreeing with the accounts (decision 4).
public sealed partial class ComposedStores
{
    private const string NotHeld = "This instance does not hold this store.";
    private const string NotInSnapshot = "The snapshot does not hold this store.";

    /// <summary>
    /// Returns each named store to its configured state, one at a time in <see cref="RegisteredStoreOrder"/>,
    /// whatever order they are named in, a name given twice counting once. Each publishes what it publishes in a
    /// whole-instance reset and no other store changes, except that naming exactly one of
    /// <see cref="StoreName.Mail"/> and <see cref="StoreName.Accounts"/> then makes the mail store's owners agree
    /// with the accounts (ADR-0195, decision 4), publishing <see cref="StoreChange.Created"/> for a mailbox that
    /// has to be made.
    /// </summary>
    /// <param name="stores">The stores, at least one.</param>
    /// <param name="cancellationToken">Cancels a wait for the content store's index lock, or for the uploads of the
    /// S3, Azure Storage or Google Cloud Storage servers.</param>
    /// <returns>A task that completes once every named store is reset.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="stores"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException"><paramref name="stores"/> is empty.</exception>
    /// <exception cref="ComposedStoreException">The instance does not hold a named store, and nothing is changed;
    /// or a store refused, such as one on disk, and the named stores before it are reset; or the mail owners could
    /// not be made to agree, which names <see cref="StoreName.Mail"/> and leaves the store just reset so.</exception>
    public Task ResetAsync(IReadOnlyCollection<StoreName> stores, CancellationToken cancellationToken) =>
        ResetStoresAsync(ControlsOf(stores), cancellationToken);

    /// <summary>
    /// Takes a snapshot of the named stores alone, in <see cref="RegisteredStoreOrder"/>, whatever order they are
    /// named in, a name given twice counting once. Changes nothing and publishes nothing.
    /// </summary>
    /// <param name="stores">The stores, at least one.</param>
    /// <param name="cancellationToken">Cancels the wait for the content store's index lock.</param>
    /// <returns>The snapshot, which only this instance restores.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="stores"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException"><paramref name="stores"/> is empty.</exception>
    /// <exception cref="ComposedStoreException">The instance does not hold a named store; or a store refused, such
    /// as one on disk, or the snapshot would pass <see cref="MaxSnapshotBytes"/> at that store.</exception>
    public Task<ComposedSnapshot> TakeSnapshotAsync(IReadOnlyCollection<StoreName> stores, CancellationToken cancellationToken) =>
        TakeSnapshotOfAsync(ControlsOf(stores), cancellationToken);

    /// <summary>
    /// Restores the named stores alone from <paramref name="snapshot"/>, one at a time in the order the snapshot
    /// holds them, a name given twice counting once. Each publishes what it publishes in a whole restore and no
    /// other store changes, except that naming exactly one of <see cref="StoreName.Mail"/> and
    /// <see cref="StoreName.Accounts"/> then makes the mail store's owners agree with the accounts (ADR-0195,
    /// decision 4).
    /// </summary>
    /// <param name="snapshot">A snapshot this instance took.</param>
    /// <param name="stores">The stores, at least one, each held by the snapshot.</param>
    /// <param name="cancellationToken">Cancels a wait for the content store's index lock, or for the uploads of the
    /// S3, Azure Storage or Google Cloud Storage servers.</param>
    /// <returns>A task that completes once every named store is restored.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="snapshot"/> or <paramref name="stores"/> is
    /// <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException"><paramref name="stores"/> is empty, or <paramref name="snapshot"/> was
    /// taken by another instance.</exception>
    /// <exception cref="ComposedStoreException">The instance does not hold a named store, or the snapshot does not,
    /// and nothing is changed; or a store refused, and the named stores before it are restored; or the mail owners
    /// could not be made to agree, which names <see cref="StoreName.Mail"/> and leaves the store just restored
    /// so.</exception>
    public Task RestoreAsync(ComposedSnapshot snapshot, IReadOnlyCollection<StoreName> stores, CancellationToken cancellationToken)
    {
        ThrowIfNotTakenHere(snapshot);
        var named = ControlsOf(stores).Select(control => control.Store).ToList();
        ThrowForTheFirstStoreMissing(named, snapshot.StoreNames, NotInSnapshot);

        return RestoreStoresAsync([.. snapshot.Taken.Where(taken => named.Contains(taken.Store))], cancellationToken);
    }

    /// <summary>Returns each named built-in store to its configured state, as <see cref="ResetAsync(IReadOnlyCollection{StoreName}, CancellationToken)"/> does.</summary>
    /// <param name="stores">The stores, at least one.</param>
    /// <param name="cancellationToken">Cancels the waits that overload describes.</param>
    /// <returns>A task that completes once every named store is reset.</returns>
    public Task ResetAsync(IReadOnlyCollection<StoreKind> stores, CancellationToken cancellationToken) =>
        ResetAsync(NamesOf(stores), cancellationToken);

    /// <summary>Takes a snapshot of the named built-in stores, as <see cref="TakeSnapshotAsync(IReadOnlyCollection{StoreName}, CancellationToken)"/> does.</summary>
    /// <param name="stores">The stores, at least one.</param>
    /// <param name="cancellationToken">Cancels the wait that overload describes.</param>
    /// <returns>The snapshot, which only this instance restores.</returns>
    public Task<ComposedSnapshot> TakeSnapshotAsync(IReadOnlyCollection<StoreKind> stores, CancellationToken cancellationToken) =>
        TakeSnapshotAsync(NamesOf(stores), cancellationToken);

    /// <summary>Restores the named built-in stores alone, as <see cref="RestoreAsync(ComposedSnapshot, IReadOnlyCollection{StoreName}, CancellationToken)"/> does.</summary>
    /// <param name="snapshot">A snapshot this instance took.</param>
    /// <param name="stores">The stores, at least one, each held by the snapshot.</param>
    /// <param name="cancellationToken">Cancels the waits that overload describes.</param>
    /// <returns>A task that completes once every named store is restored.</returns>
    public Task RestoreAsync(ComposedSnapshot snapshot, IReadOnlyCollection<StoreKind> stores, CancellationToken cancellationToken) =>
        RestoreAsync(snapshot, NamesOf(stores), cancellationToken);

    private static IReadOnlyCollection<StoreName> NamesOf(IReadOnlyCollection<StoreKind> stores)
    {
        ArgumentNullException.ThrowIfNull(stores);
        return [.. stores.Select(store => (StoreName)store)];
    }

    // The named stores' controls, in RegisteredStoreOrder, refused before anything changes.
    private IReadOnlyList<ComposedStoreRegistration> ControlsOf(IReadOnlyCollection<StoreName> stores)
    {
        ArgumentNullException.ThrowIfNull(stores);
        var named = stores.ToHashSet();
        if (named.Count == 0)
        {
            throw new ArgumentException("No store is named.", nameof(stores));
        }

        ThrowForTheFirstStoreMissing(named, RegisteredStoreOrder, NotHeld);
        return [.. controls.Where(control => named.Contains(control.Store))];
    }

    // Names the first missing store in declaration order of the built-in stores, then custom ones by name (ADR-0195, decision 2).
    private static void ThrowForTheFirstStoreMissing(IEnumerable<StoreName> named, IEnumerable<StoreName> held, string refusal)
    {
        var missing = named.Except(held)
            .OrderBy(name => name.TryGetStoreKind(out var kind) ? (int)kind : int.MaxValue)
            .ThenBy(name => name.Text, StringComparer.Ordinal)
            .ToList();
        if (missing.Count > 0)
        {
            throw new ComposedStoreException(missing[0], refusal);
        }
    }

    private void ThrowIfNotTakenHere(ComposedSnapshot snapshot)
    {
        ArgumentNullException.ThrowIfNull(snapshot);
        if (!ReferenceEquals(snapshot.Owner, this))
        {
            throw new ArgumentException("The snapshot was taken by another instance.", nameof(snapshot));
        }
    }

    private async Task ResetStoresAsync(IReadOnlyList<ComposedStoreRegistration> reset, CancellationToken cancellationToken)
    {
        var separatesMailAndAccounts = HoldsExactlyOneOfMailAndAccounts(reset.Select(control => control.Store));
        foreach (var control in reset)
        {
            await RunStoreStepAsync(control.Store, "reset", () => control.ResetAsync(cancellationToken), separatesMailAndAccounts);
        }
    }

    private async Task RestoreStoresAsync(IReadOnlyList<TakenSnapshot> restored, CancellationToken cancellationToken)
    {
        var separatesMailAndAccounts = HoldsExactlyOneOfMailAndAccounts(restored.Select(taken => taken.Store));
        foreach (var taken in restored)
        {
            await RunStoreStepAsync(taken.Store, "restored", () => taken.RestoreAsync(cancellationToken), separatesMailAndAccounts);
        }
    }

    private static bool HoldsExactlyOneOfMailAndAccounts(IEnumerable<StoreName> stores) =>
        stores.Count(store => store == StoreName.Mail || store == StoreName.Accounts) == 1;

    // One store's reset or restore. When the operation separates the mail store from the accounts, the step of the
    // one it holds is followed at once, before any later store, by making the mail owners agree with the accounts;
    // a failure of that is the mail store's.
    private async Task RunStoreStepAsync(StoreName store, string done, Func<Task> step, bool separatesMailAndAccounts)
    {
        var mailEligibleBefore = separatesMailAndAccounts && (store == StoreName.Mail || store == StoreName.Accounts)
            ? mailOwnerAgreement.ReadMailEligibleNames()
            : null;
        await RunNamingTheStoreAsync(store, done, step);
        if (mailEligibleBefore is not null)
        {
            await RunNamingTheStoreAsync(
                StoreName.Mail, done, () => Run(() => mailOwnerAgreement.MakeMailOwnersAgree(mailEligibleBefore)));
        }
    }
}
