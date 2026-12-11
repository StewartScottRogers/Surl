using Surl.Control;
using Surl.Protocol.Abstractions;

namespace Surl.Composition.Stores;

/// <summary>
/// An opaque, in-memory snapshot of one composed instance's stores (ADR-0124, decision 3): one
/// snapshot per store it holds, taken by <see cref="ComposedStores.TakeSnapshotAsync(CancellationToken)"/>,
/// <see cref="ComposedStores.TakeSnapshotAsync(StoreName, CancellationToken)"/> or
/// <see cref="ComposedStores.TakeSnapshotAsync(IReadOnlyCollection{StoreName}, CancellationToken)"/> and given
/// back, whole by <see cref="ComposedStores.RestoreAsync(ComposedSnapshot, CancellationToken)"/> or some of its
/// stores by
/// <see cref="ComposedStores.RestoreAsync(ComposedSnapshot, IReadOnlyCollection{StoreName}, CancellationToken)"/>,
/// to the instance that took it, and to no other, any number of times.
/// </summary>
/// <remarks>
/// Public because more than one host calls it, but not a supported programming interface: it may
/// change in any release (ADR-0099, decision 1).
/// </remarks>
public sealed class ComposedSnapshot : IControlSnapshot
{
    internal ComposedSnapshot(ComposedStores owner, IReadOnlyList<TakenSnapshot> taken)
    {
        Owner = owner;
        Taken = taken;
    }

    /// <summary>
    /// Every store the snapshot holds, built in or not, in the order they were taken, that of
    /// <see cref="ComposedStores.RegisteredStoreOrder"/>.
    /// </summary>
    public IReadOnlyList<StoreName> StoreNames => [.. Taken.Select(snapshot => snapshot.Store)];

    /// <summary>
    /// The built-in stores the snapshot holds, in the order they were taken; a store with no
    /// <see cref="StoreKind"/> is left out and is listed by <see cref="StoreNames"/>.
    /// </summary>
    public IReadOnlyList<StoreKind> Stores => [.. BuiltInStoresOf(StoreNames)];

    /// <summary>
    /// The bytes the snapshot holds, every store's together, as each store counts them; never more
    /// than <see cref="ComposedStores.MaxSnapshotBytes"/>.
    /// </summary>
    public long ByteCount => Taken.Sum(snapshot => snapshot.ByteCount);

    private static IEnumerable<StoreKind> BuiltInStoresOf(IEnumerable<StoreName> names)
    {
        foreach (var name in names)
        {
            if (name.TryGetStoreKind(out var kind))
            {
                yield return kind;
            }
        }
    }

    /// <summary>The instance whose stores were copied, the only one that restores it.</summary>
    internal ComposedStores Owner { get; }

    /// <summary>Each store's snapshot, in the order they are restored.</summary>
    internal IReadOnlyList<TakenSnapshot> Taken { get; }
}
