using Surl.Protocol.Abstractions;

namespace Surl.Control;

/// <summary>
/// One held store and the seed, read and list operations it describes, as the control endpoint's
/// <c>GET /v1/stores</c> lists them (ADR-0200 decision 5).
/// </summary>
/// <param name="Store">The store's name.</param>
/// <param name="Operations">The store's operations, at least one, in the order the store declares them.</param>
public sealed record ControlStoreDescription(StoreName Store, IReadOnlyList<StoreOperation> Operations);
