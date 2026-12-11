using Surl.Protocol.Abstractions;

namespace Surl.Composition.Stores;

/// <summary>
/// One store's part of a <c>ComposedSnapshot</c>: which store, the bytes it keeps alive, and
/// how to put it back into the store that took it.
/// </summary>
/// <param name="Store">The store.</param>
/// <param name="ByteCount">The bytes the store's snapshot holds, as the store counts them.</param>
/// <param name="RestoreAsync">Replaces the store's contents with the snapshot's.</param>
public sealed record TakenSnapshot(StoreName Store, long ByteCount, Func<CancellationToken, Task> RestoreAsync);
