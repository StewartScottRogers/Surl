namespace Surl.Protocol.Abstractions;

/// <summary>
/// One seed, read or list operation a store describes as data, so a host can serve any store without knowing it
/// (ADR-0200, decision 5). Operation names are unique in a store and follow the snake_case rule of
/// <see cref="StoreName"/>. A <see cref="StoreOperationKind.Seed"/> changes the store, never consults the fault plan
/// and publishes <c>Seeded</c>; a <see cref="StoreOperationKind.Read"/> or <see cref="StoreOperationKind.List"/>
/// publishes nothing.
/// </summary>
/// <param name="Name">The operation's snake_case name.</param>
/// <param name="Kind">What the operation does to the store.</param>
/// <param name="Description">What the operation does, in a sentence.</param>
/// <param name="Arguments">The arguments it takes.</param>
/// <param name="RunAsync">
/// Runs the operation with arguments already checked by <see cref="StoreArgumentValues"/>, writing its result
/// members, in order, to the writer. A refusal of the store's own is a <see cref="StoreOperationRefusedException"/>.
/// </param>
public sealed record StoreOperation(
    string Name,
    StoreOperationKind Kind,
    string Description,
    IReadOnlyList<StoreArgument> Arguments,
    Func<StoreArgumentValues, IStoreResultWriter, CancellationToken, Task> RunAsync)
{
    /// <summary>
    /// Refuses arguments that can be judged without running the operation, so a host that must refuse before any
    /// seed runs (<c>--seed</c>) can. It throws <see cref="StoreOperationRefusedException"/> and changes nothing;
    /// <see langword="null"/>, the default, judges nothing. <see cref="RunAsync"/> still refuses the same arguments.
    /// </summary>
    public Action<StoreArgumentValues>? CheckArguments { get; init; }
}
