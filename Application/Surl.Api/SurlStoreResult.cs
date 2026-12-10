using System.Text.Json;
using Surl.Protocol.Abstractions;

namespace Surl.Api;

/// <summary>
/// What <see cref="SurlServer.RunStoreOperationAsync"/> gives back: the members the operation wrote, as one JSON
/// object, in order, in snake_case (ADR-0200, decision 5).
/// </summary>
/// <param name="Store">The store that ran the operation.</param>
/// <param name="Operation">The operation's name.</param>
/// <param name="Kind">What the operation does to the store.</param>
/// <param name="Json">The result object; it stays valid after the call returns.</param>
public sealed record SurlStoreResult(StoreName Store, string Operation, StoreOperationKind Kind, JsonElement Json);
