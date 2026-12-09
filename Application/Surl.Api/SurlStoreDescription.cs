using Surl.Protocol.Abstractions;

namespace Surl.Api;

/// <summary>
/// One store a running server holds and the seed, read and list operations it describes, as
/// <see cref="SurlServer.DescribeStores"/> lists them (ADR-0200, decision 5).
/// </summary>
/// <param name="Store">The store's name.</param>
/// <param name="Operations">The store's operations, at least one, in the order the store declares them.</param>
public sealed record SurlStoreDescription(StoreName Store, IReadOnlyList<StoreOperation> Operations);
