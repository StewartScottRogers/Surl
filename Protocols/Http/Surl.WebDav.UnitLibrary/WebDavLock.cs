namespace Surl.WebDav;

/// <summary>
/// One write lock (RFC 4918, sections 6 and 7) as <see cref="WebDavLockTable"/> holds it and a snapshot keeps it.
/// </summary>
/// <param name="Token">The lock token, <c>urn:uuid:</c> and a version 4 UUID (without the angle brackets).</param>
/// <param name="Key">The resource the lock was made on (see <see cref="WebDavState"/>'s key form).</param>
/// <param name="IsExclusive">Whether the lock is exclusive; otherwise it is shared.</param>
/// <param name="IsDeep">Whether the lock reaches everything under a collection (<c>Depth: infinity</c>).</param>
/// <param name="OwnerXml">The <c>owner</c> element as the client sent it, serialized; <see langword="null"/> when it sent none.</param>
/// <param name="Account">The account that made the lock; <see langword="null"/> for an anonymous caller.</param>
/// <param name="Expires">The instant of the injected <see cref="TimeProvider"/> at which the lock ends.</param>
public sealed record WebDavLock(string Token, string Key, bool IsExclusive, bool IsDeep, string? OwnerXml, string? Account, DateTimeOffset Expires);
