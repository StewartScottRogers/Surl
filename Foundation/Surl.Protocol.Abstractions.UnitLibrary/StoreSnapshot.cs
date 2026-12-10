namespace Surl.Protocol.Abstractions;

/// <summary>What <see cref="ISurlStore.TakeSnapshotAsync"/> returns: the bytes held and the restore.</summary>
/// <param name="ByteCount">The bytes the snapshot holds, checked against the bytes still free.</param>
/// <param name="RestoreAsync">Puts back exactly what was taken.</param>
public sealed record StoreSnapshot(long ByteCount, Func<CancellationToken, Task> RestoreAsync);
