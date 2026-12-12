namespace Surl.WebDav;

/// <summary>
/// What <see cref="WebDavState.Snapshot"/> takes and <see cref="WebDavState.Restore"/> puts back (ADR-0213 decision 6).
/// </summary>
/// <param name="DeadProperties">Every dead property, in ordinal order of path and then in the order it was set.</param>
/// <param name="Locks">Every lock, in ordinal order of resource and then token, each with its absolute expiry; none when
/// <see langword="null"/>.</param>
public sealed record WebDavStateSnapshot(IReadOnlyList<DeadPropertyEntry> DeadProperties, IReadOnlyList<WebDavLock>? Locks = null);
