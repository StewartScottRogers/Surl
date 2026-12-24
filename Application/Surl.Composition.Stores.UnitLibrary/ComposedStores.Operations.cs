using Surl.Protocol.Abstractions;

namespace Surl.Composition.Stores;

// Running any held store's seed, read and list operations by name (ADR-0200 decision 5, BL-2478).
public sealed partial class ComposedStores
{
    /// <summary>
    /// Describes the operations of each held store that has at least one, in registered order. A store that
    /// describes no operation, as <c>exchanges</c>, <c>producers</c> and <c>sessions</c> do, and <c>uploads</c> without
    /// <c>--resumable-uploads</c>, is left out.
    /// </summary>
    /// <returns>One description per store with operations.</returns>
    public IReadOnlyList<StoreDescription> DescribeStores() =>
    [
        .. heldStores
            .Where(held => held.Operations.Count > 0)
            .Select(held => new StoreDescription(held.Name, held.Operations)),
    ];

    /// <summary>
    /// Runs one operation of one held store. The arguments are checked first, so a refusal that names a store, an
    /// operation or an argument changes nothing. A seed does not consult the fault plan.
    /// </summary>
    /// <param name="store">The store's name.</param>
    /// <param name="operation">The operation's name.</param>
    /// <param name="arguments">The typed argument values by name.</param>
    /// <param name="writer">Receives the operation's result.</param>
    /// <param name="cancellationToken">Cancels the operation.</param>
    /// <returns>A task that completes when the operation has.</returns>
    /// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
    /// <exception cref="StoreNotFoundException">No held store has that name, or the store has no such operation.</exception>
    /// <exception cref="StoreArgumentException">An argument is missing, unknown or of the wrong type.</exception>
    /// <exception cref="StoreOperationRefusedException">The store refused, for example for a quota.</exception>
    public async Task RunOperationAsync(
        StoreName store,
        string operation,
        IReadOnlyDictionary<string, StoreArgumentValue> arguments,
        IStoreResultWriter writer,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(operation);
        ArgumentNullException.ThrowIfNull(arguments);
        ArgumentNullException.ThrowIfNull(writer);
        var held = heldStores.FirstOrDefault(candidate => candidate.Name == store)
            ?? throw new StoreNotFoundException($"no store named '{store.Text}' is held by this instance");
        var chosen = held.Operations.FirstOrDefault(candidate => candidate.Name == operation)
            ?? throw new StoreNotFoundException($"the store '{store.Text}' has no operation '{operation}'");
        var checkedArguments = StoreArgumentValues.Check(chosen, arguments);

        try
        {
            await chosen.RunAsync(checkedArguments, writer, cancellationToken);
        }
        catch (Exception failure) when (failure is IOException or UnauthorizedAccessException)
        {
            // A save the disk refuses is the store's refusal of this call, never a crash of the host.
            throw new StoreOperationRefusedException(failure.Message);
        }
    }
}
