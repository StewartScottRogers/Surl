namespace Surl.Protocol.Abstractions;

/// <summary>What <see cref="ISurlStore.LoadAsync"/> is given to read from.</summary>
/// <param name="Folder">The store's own folder.</param>
/// <param name="StateRoot">
/// The <c>.surl</c> folder itself, read-only, for a store that still reads a path older versions used; writing or
/// deleting through it throws <see cref="NotSupportedException"/>.
/// </param>
public sealed record StoreLoadContext(IStoreFolder Folder, IStoreFolder StateRoot);
