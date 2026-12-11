using Surl.Protocol.Abstractions;

namespace Surl.Composition.Stores;

/// <summary>
/// What one held store lets a host seed, read and list by name (ADR-0200 decision 5).
/// </summary>
/// <param name="Store">The store's name.</param>
/// <param name="Operations">The store's operations, at least one, in the order the store declares them.</param>
public sealed record StoreDescription(StoreName Store, IReadOnlyList<StoreOperation> Operations);
