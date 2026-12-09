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
        var named = ControlsOf(stores).Select(control => control.Name).ToList();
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
    private IReadOnlyList<ISurlStore> ControlsOf(IReadOnlyCollection<StoreName> stores)
    {
        ArgumentNullException.ThrowIfNull(stores);
        var named = stores.ToHashSet();
        if (named.Count == 0)
        {
            throw new ArgumentException("No store is named.", nameof(stores));
        }

        ThrowForTheFirstStoreMissing(named, RegisteredStoreOrder, NotHeld);
        return [.. controls.Where(control => named.Contains(control.Name))];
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

    private async Task ResetStoresAsync(IReadOnlyList<ISurlStore> reset, CancellationToken cancellationToken)
    {
        var agreements = AgreementsSeparatedBy(reset.Select(control => control.Name));
        foreach (var control in reset)
        {
            await RunStoreStepAsync(
                control.Name, "reset", () => control.ResetAsync(cancellationToken), agreements, cancellationToken);
        }
    }

    private async Task RestoreStoresAsync(IReadOnlyList<TakenSnapshot> restored, CancellationToken cancellationToken)
    {
        var agreements = AgreementsSeparatedBy(restored.Select(taken => taken.Store));
        foreach (var taken in restored)
        {
            await RunStoreStepAsync(
                taken.Store, "restored", () => taken.RestoreAsync(cancellationToken), agreements, cancellationToken);
        }
    }

    // The agreements the registered stores declare (ADR-0200, decision 3) whose two stores the operation separates:
    // exactly one of the declaring store and its partner is covered. Each is run after the step of the covered one.
    private List<DeclaredAgreement> AgreementsSeparatedBy(IEnumerable<StoreName> covered)
    {
        var coveredNames = covered.ToHashSet();
        return
        [
            .. controls
                .SelectMany(control => control.Agreements.Select(agreement => new DeclaredAgreement(control.Name, agreement)))
                .Where(declared => coveredNames.Contains(declared.Declarer) != coveredNames.Contains(declared.Agreement.Partner)),
        ];
    }

    // One store's reset or restore. Each separating agreement whose covered store this is follows at once, before any
    // later store; a failure of it is the declaring store's.
    private static async Task RunStoreStepAsync(
        StoreName store, string done, Func<Task> step, List<DeclaredAgreement> agreements, CancellationToken cancellationToken)
    {
        await RunNamingTheStoreAsync(store, done, step);
        foreach (var declared in agreements.Where(declared => declared.IsCoveredBy(store)))
        {
            await RunNamingTheStoreAsync(declared.Declarer, done, () => declared.Agreement.AgreeAsync(cancellationToken));
        }
    }

    private sealed record DeclaredAgreement(StoreName Declarer, StoreAgreement Agreement)
    {
        // The one of the two stores the operation covers is the one whose step the agreement follows.
        public bool IsCoveredBy(StoreName store) => store == Declarer || store == Agreement.Partner;
    }
}